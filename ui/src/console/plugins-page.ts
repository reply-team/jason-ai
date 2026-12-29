import { effect, signal, untracked } from '@preact/signals-react';
import type {
    JournalEntry,
    ListedPlugin,
    NotificationNameRequest,
    NotificationTestRequest,
    NotificationTestResponse,
    NotificationsInfo,
    PluginGrantRequest,
    PluginSetConfigRequest,
    PluginUnsetConfigRequest,
    PluginRegistry,
    ReloadReport,
    SubscriptionKind,
    SubscriptionRun,
    Page,
} from '../api/types';
import type { DesktopPluginCatalog } from '../platform/desktop';
import { joined, t } from '../platform/i18n';
import type { MessageKey } from '../locale/en';
import { route } from '../router';
import * as shell from '../shell/shell';
import { relative, when } from '../time/format';
import { act, argsOf, define } from './actions';
import { html, type Html } from './html';
import {
    bindingFields,
    declaredOf,
    deliveryOf,
    fieldOf,
    isOption,
    optionValueOf,
    testedOf,
    type BindingField,
    type DeclaredSetting,
} from './plugins-contract';
import {
    askedOf,
    countsOf,
    defaultFilters,
    failerOf,
    failerOfKind,
    groupOf as groupOfRow,
    guideOf,
    knownEnough,
    leftToDo,
    listFilters,
    listGroups,
    listOf,
    nameOf,
    rowActOf,
    rowActsOf,
    searchWords,
    shownOf,
    standingOf,
    failedAt,
    stoppedElsewhere,
    type Asked,
    type Capability,
    type LeftToDo,
    type ListFilter,
    type ListGroup,
    type ListRow,
    type PluginFacts,
    type PluginState,
    type Standing,
} from './plugins-model';
import { beginsForPlugin, pluginChatOffer } from './plugins-chat';
import { followRewound } from './plugins-rewound';
import { packageActs, refused } from './plugins-seam';
import { kindRuns, pluginFacts, pluginRegistry, retryFailers, subscribedKinds, testedChannels } from './plugins-state';
import { info } from '../shell/shell';
import { clock, here, messageOf, mounted, streamState, tickEvery } from './state';
import { readUnavailable } from './unavailable';

// The Plugins page and a plugin's own page: what each installed plugin is, the one state word that says whether it works
// and what it waits on, what it asks for with Allow and Take back, a notification plugin's switch and its last delivery,
// and what a subscriber writes, with its runs and its earlier facts sent again. Every fact is the runtime's or the
// desktop's; an act is one operation (`plugin.grant`, `plugin.revoke`, `plugin.reload`, `notification.enable` and
// `disable`, `subscription.runs` and `rewind`, `plugin.set_config` and `unset_config`, `notification.name` and `test`) or
// one member of the desktop's seam (`plugins-seam.ts`). A runtime that does not yet say a plugin's settings gets a named
// placeholder where the settings, the options, the naming of a channel and the test stand (`plugins-contract.ts`).

/** The catalog as the desktop read it, or why it could not be read; null where it carries none or has not answered. */
const catalog = signal<{ read: DesktopPluginCatalog } | { refused: string } | null>(null);
/** The catalog's description of each package it offers, by id, as the desktop's `pluginInfo` answered it. */
const descriptions = signal<Readonly<Record<string, string>>>({});
/**
 * The description of each plugin that was installed while the console runs, by id, as its manifest gave it: what its row
 * keeps once it is removed, until the catalog's is read.
 */
const manifested = signal<Readonly<Record<string, string>>>({});
/** The ids whose description is being asked of the desktop now, so none is asked twice at once. */
const describing = new Set<string>();
/** The ids whose description the desktop refused or answered empty in this visit: not asked again until it ends. */
const unasked = new Set<string>();
/**
 * The list's filters ticked while the person is in Plugins: every one but Coming soon as they arrive. Kept in this
 * module's memory alone, never stored, and set again when the screen is taken off (`forgetList`).
 */
const ticked = signal<ReadonlySet<ListFilter>>(defaultFilters());
/** The words typed in the list's search while the person is in Plugins, kept as the filters are; nothing is asked as they are typed. */
const searched = signal('');
/** Whether every kind a subscriber is told about is shown under What it writes, past the first few. */
const allKinds = signal(false);
/** What the page is doing, by the act's key; null while nothing. */
const busy = signal<string | null>(null);
/**
 * What the last act refused, in the runtime's or the desktop's words; null when nothing was refused. It belongs to the
 * visit the act was made in, and goes when the page shown changes.
 */
const failure = signal<string | null>(null);
/** What the last act did, in one line; null when it said nothing. It belongs to its visit, as a refusal does. */
const said = signal<string | null>(null);
/** The kind whose runs are shown, and what was read of them. */
const history = signal<{ kind: string; runs: SubscriptionRun[] | null } | null>(null);
/**
 * The text of the field for a host of the person's own in this visit, by the plugin's id: the host of an address they
 * typed and saved on the page, or what they typed in the field. It is dropped whenever the page shown changes, and never
 * read back, since the runtime never answers a value.
 */
const typedHost = signal<{ id: string; host: string } | null>(null);
/**
 * What the person typed in a setting's field or a binding's field and has not saved yet, by the plugin's id and the
 * field, so a repaint draws it again: kept in this module's memory alone, a secret's too, and never in stored state, the
 * address or a log. A field's draft goes at its save, and every draft when the visit ends (`leave`). It is no signal: what
 * is typed is already on the page, and only a repaint reads it.
 */
const drafts = new Map<string, string>();
const draftKey = (id: string, field: string): string => `${id}\u0000${field}`;
/** The draft of one field, or the empty text. */
const draftOf = (id: string, field: string): string => drafts.get(draftKey(id, field)) ?? '';
/** How many fields' drafts the page holds now, read by its tests: none once a visit ends, the screen taken off included. */
export const draftsHeld = (): number => drafts.size;
/** Whether the list holds a search typed or a filter set other than the visit's start, read by its tests. */
export const listHeld = (): boolean => {
    const first = defaultFilters();
    return (
        searched.peek() !== '' ||
        ticked.peek().size !== first.size ||
        [...first].some((each) => !ticked.peek().has(each))
    );
};
/** Whether the page holds a host typed in the field for one of the person's own, read by its tests. */
export const hostHeld = (): boolean => (typedHost.peek()?.host ?? '') !== '';
/** The confirmation of sending earlier facts again, with what the person chose; null while it is not asked. */
const rewind = signal<{ kind: string; since: string } | null>(null);
/** The removal asked and not confirmed yet, by the plugin's id. */
const removing = signal<string | null>(null);
/** The named channel whose binding is being changed, by its plugin's id; null while none is. It belongs to its visit. */
const changingChannel = signal<string | null>(null);
/** The page's reads that take the catalog too, in order: only the last one asked reads it, once its plugins are read. */
let reads = 0;
/** The catalog's reads in order, apart from the page's: an act reads the plugins again without the catalog. */
let catalogReads = 0;
/** The console's mounts, counted: a description asked under an earlier one is not kept. */
let mounts = 0;
/** The reads of what is drawn beside the plugins, by generation: a console mounted afresh starts a new one. */
let besideReads = 0;
/** Whether a read of what is drawn beside the plugins is under way, and whether another was asked meanwhile. */
let reading = false;
let again = false;
/** Whether the next of those reads takes the runtime's report too, what each channel did last being in it. */
let report = false;
/** Each kind as `subscription.list` answered it when its runs were last read: its runs are read again once it moved. */
const readAt = new Map<string, string>();
/**
 * How many times the list or a plugin's page was shown: a read under way as one was keeps no kind as read whose runs it
 * did not read itself, so the read after it does.
 */
let shows = 0;
/** The tests the page sent, counted: a read of the tests begun before one answered does not take its outcome away. */
let testsSent = 0;
/**
 * The visits of the Plugins screen, counted: one more each time the place shown changes (the list, a plugin's page,
 * another screen). An act's answer is said only in the visit it was made in.
 */
let visits = 0;

/**
 * How many times facts were sent again, or may have been: a read begun before the last one says nothing of what came
 * after it.
 */
let rewinds = 0;

/** How many kinds What it writes shows before See all. */
const fewKinds = 6;
/** How many runs of a kind are read at most to know its state: the newest, and earlier ones while it decides nothing. */
const fewRuns = 5;

/** Forgets what the page held, for a console mounted afresh. */
export function resetPluginsPage(): void {
    reads++;
    catalogReads++;
    mounts++;
    besideReads++;
    reading = false;
    again = false;
    report = false;
    readAt.clear();
    rewound.stop();
    visits++;
    catalog.value = null;
    descriptions.value = {};
    manifested.value = {};
    describing.clear();
    unasked.clear();
    ticked.value = defaultFilters();
    searched.value = '';
    allKinds.value = false;
    busy.value = null;
    failure.value = null;
    said.value = null;
    history.value = null;
    kindRuns.value = {};
    typedHost.value = null;
    drafts.clear();
    rewind.value = null;
    removing.value = null;
    changingChannel.value = null;
    subscribedKinds.value = [];
    retryFailers.value = {};
    testedChannels.value = new Map();
}

const acts = () => packageActs(here().desktop);

/**
 * Reads what the page draws: the plugins (with the routes the mode strip reads beside them) and the runtime's report;
 * what is read beside the plugins follows each answer of them (`followPlugins`). The desktop's catalog is read beside
 * them, never awaited: once a visit, and again after an install or an update, never after every act. An act that reads the
 * plugins again without it, before the visit's own read ended, does not take the visit's catalog away.
 */
export async function readPlugins(options: { catalog: boolean } = { catalog: true }): Promise<void> {
    const mine = options.catalog ? ++reads : null;
    const api = here().api;
    await Promise.all([readUnavailable(api), shell.load(api)]);
    if (mine !== null && mine === reads) void readCatalog();
}

/**
 * Follows the plugins the console keeps, for as long as the console runs, whichever screen is shown: each time it keeps
 * a new answer of them — its own read as it starts, on a reload the journal says or when its stream opens again, the
 * Plugins page's read, or the registry a grant, a revoke, a reload or a setting answered — it reads what is drawn beside
 * them (`readBesideSoon`), so the count beside Plugins in the sidebar holds the same facts the page does, and it keeps each
 * installed plugin's description, for its row once it is removed, here or by a command elsewhere. The function it returns
 * stops it.
 */
export function followPluginFacts(): () => void {
    return effect(() => {
        const registry = pluginRegistry.value;
        untracked(() => {
            if (registry === null) return;
            keepDescriptions(registry);
            readBesideSoon();
        });
    });
}

/** Keeps the description of each plugin installed now, over what an earlier version of it said. */
function keepDescriptions(registry: PluginRegistry): void {
    const next = { ...manifested.value };
    for (const { id, description } of registry.plugins)
        if (description !== null && description !== '') next[id] = description;
    manifested.value = next;
}

/**
 * Forgets that a kind's runs were read as it stands, or every kind's, so the next read reads them whatever the kind says:
 * after its facts were sent again its record reads as it did before once they are taken, its cursor where it stood. The
 * console calls it for each rewind the journal says, whoever made it, and for all where the stream may have missed one.
 */
export function forgetRuns(kind?: string): void {
    rewinds++;
    if (kind === undefined) readAt.clear();
    else readAt.delete(kind);
}

/** What the page draws of the runtime's report: what each channel did last, and what the release publishes. */
const readShell = () => shell.loadQuietly(here().api, (of) => [of.notifications, of.released_plugins]);

/**
 * Whether the person is in a choice or a date of the page: a list open or a date half typed is lost where the page is
 * drawn again, and no draft holds it.
 */
function picking(): boolean {
    const active = document.activeElement;
    return (
        (active instanceof HTMLSelectElement || (active instanceof HTMLInputElement && active.type === 'date')) &&
        active.closest('.plugins-page') !== null
    );
}

/**
 * The console's tick while the list or a plugin's page is shown: what the plugins did is read again, in the background.
 * Nothing is read while the window is hidden, while an act or another read is under way, while the person is picking, or
 * where the follow of facts sent again reads before the next tick.
 */
function readOnTick(): void {
    if (document.visibilityState === 'hidden' || reading || busy.value !== null || picking()) return;
    if (rewound.dueWithin(tickEvery)) return;
    // Only an open stream says a rewind, which alone changes a kind's runs and leaves its record as it was.
    if (streamState.value.status !== 'open') readAt.clear();
    readBesideSoon(true);
}

/**
 * Follows the place the Plugins screen shows while it is mounted: each time the list or a plugin's page is shown, it
 * reads again what is drawn beside the plugins, each kind's runs whatever the kind says, and while it is shown, at each
 * tick of the console, what moved (`readOnTick`); and each time the place changes — another plugin's page, the list, or
 * another screen, the screen taken off included — the visit ends: what the last act said and the host typed in it go,
 * and an act that answers later says nothing. The function it returns stops it.
 */
export function followPlugins(): () => void {
    let shown: string | null | undefined;
    let last = clock.value;
    const ticks = effect(() => {
        const now = clock.value;
        untracked(() => {
            if (now === last) return;
            last = now;
            if (shown != null) readOnTick();
        });
    });
    const stop = effect(() => {
        const at = route.value;
        const place = at.screen === 'plugins' ? (at.id ?? '') : null;
        untracked(() => {
            if (place === shown) return;
            // The screen's own first read takes the runtime's report too (`readPlugins`).
            const moved = shown !== undefined;
            shown = place;
            leave();
            if (place === null) return;
            shows++;
            readAt.clear();
            readBesideSoon(moved);
        });
    });
    // The screen taken off ends the visit too, also where the address does not change, as when the console is taken off
    // for Pair again: an act that answers later says nothing, and every field typed and not saved goes at once, so no
    // secret typed stays in memory while nothing shows it. What was said goes when the screen is shown again, whose
    // first place is a change; a signal written here would draw a page that is being taken off, so the host typed in the
    // field for one of the person's own is emptied where it is held, unannounced, and the next visit's start drops it.
    return () => {
        ticks();
        stop();
        visits++;
        rewound.stop();
        drafts.clear();
        forgetList();
        const held = typedHost.peek();
        if (held !== null) held.host = '';
    };
}

/** Ends a visit: what an act said in it, the host typed in it, and what was typed in its fields and not saved, go. */
function leave(): void {
    visits++;
    rewound.stop();
    if (said.value !== null) said.value = null;
    if (failure.value !== null) failure.value = null;
    if (typedHost.value !== null) typedHost.value = null;
    if (removing.value !== null) removing.value = null;
    if (changingChannel.value !== null) changingChannel.value = null;
    drafts.clear();
    unasked.clear();
}

/**
 * The search typed and the filters ticked go: every filter but Coming soon is ticked again. They are kept while the person
 * stays inside Plugins, the list and each plugin's page, and go when the screen is taken off, as another screen of the
 * console does, and at a reload or a new start, which hold nothing.
 */
function forgetList(): void {
    if (searched.value !== '') searched.value = '';
    const first = defaultFilters();
    if (ticked.value.size !== first.size || [...first].some((each) => !ticked.value.has(each))) ticked.value = first;
}

/**
 * Reads what is drawn beside the plugins the console keeps: at most one read at a time, and one more after it where
 * another was asked meanwhile, so the last answer of the plugins is always read after and a burst of answers costs two.
 * With `told`, the runtime's report is read beside it.
 */
function readBesideSoon(told = false): void {
    report ||= told;
    if (reading) {
        again = true;
        return;
    }
    reading = true;
    const generation = besideReads;
    void (async () => {
        try {
            do {
                again = false;
                const shell = report ? readShell() : undefined;
                report = false;
                await Promise.all([shell, readBeside(generation)]);
            } while (again && generation === besideReads);
        } finally {
            if (generation === besideReads) {
                reading = false;
                rewound.readDone();
            }
        }
    })();
}

/**
 * Reads what is drawn beside the plugins: the channels' tests where a channel sends them, and the subscribed kinds where a
 * subscriber is installed, with the newest runs of each kind that moved, or was sent again, since its runs were last read
 * — for the last of each, whether it failed, and which plugin failed a run tried again. A kind that did neither keeps what
 * was read of it, and so does one whose runs could not be read, which is read again the next time. What is read and is as
 * it was is not kept anew, so nothing is drawn again for it.
 */
async function readBeside(generation: number): Promise<void> {
    const registry = pluginRegistry.value;
    if (registry === null) return;
    const current = () => generation === besideReads;
    const api = here().api;
    // A channel's tests are read only from a runtime that says a plugin's settings, which is the one that sends them.
    const testable = registry.plugins.some((each) => each.kind === 'notification' && each.config !== undefined);
    const sentBefore = testsSent;
    const tests = testable
        ? api
              .call<Page<JournalEntry>>('journal.list', { kind: 'notification_tested', limit: 50 })
              .then((lines) => {
                  if (!current() || sentBefore !== testsSent) return;
                  const read = testedOf(lines.items);
                  if (JSON.stringify([...read]) !== JSON.stringify([...testedChannels.value]))
                      testedChannels.value = read;
              })
              .catch(() => undefined)
        : Promise.resolve();
    if (registry.plugins.some((each) => each.kind === 'subscriber')) await readKinds(current);
    await tests;
}

/**
 * The kinds whose earlier facts were sent again, followed until their runs ended and were read (`plugins-rewound.ts`), when
 * the History open on such a kind is read once more; no longer than the visit.
 */
const rewound = followRewound({
    kinds: () => subscribedKinds.value,
    runsRead: (kind) => readAt.get(kind.kind) === JSON.stringify(kind),
    read: () => readBesideSoon(),
    ended: (kind) => {
        if (history.value?.kind === kind) readHistory(kind, false);
    },
});

async function readKinds(current: () => boolean): Promise<void> {
    const api = here().api;
    const sent = rewinds;
    const showing = shows;
    const page = await api.call<Page<SubscriptionKind>>('subscription.list').catch(() => null);
    if (page === null || !current()) return;
    if (JSON.stringify(page.items) !== JSON.stringify(subscribedKinds.value)) subscribedKinds.value = page.items;
    const known = kindRuns.value;
    const read = await Promise.all(
        page.items.map(async (kind) => {
            const at = JSON.stringify(kind);
            const before = known[kind.kind];
            if (before !== undefined && readAt.get(kind.kind) === at)
                return { kind: kind.kind, runs: before, at, kept: true };
            const runs = await newestRuns(kind).catch(() => null);
            if (runs === null) return { kind: kind.kind, runs: before, at: null, kept: true };
            const same = before !== undefined && JSON.stringify(runs) === JSON.stringify(before);
            return { kind: kind.kind, runs: same ? before : runs, at, kept: false };
        }),
    );
    if (!current()) return;
    readAt.clear();
    const runs: Record<string, readonly SubscriptionRun[]> = {};
    for (const each of read) {
        if (each.at !== null && sent === rewinds && (!each.kept || showing === shows)) readAt.set(each.kind, each.at);
        if (each.runs !== undefined) runs[each.kind] = each.runs;
    }
    const same =
        Object.keys(runs).length === Object.keys(known).length &&
        Object.entries(runs).every(([kind, each]) => known[kind] === each);
    if (!same) kindRuns.value = runs;
    // The History left open is read again while the newest runs it holds are others, so also after a read of it was
    // refused; one whose facts the page follows, as they end.
    const open = history.value;
    const newest = open === null ? undefined : runs[open.kind];
    if (open !== null && open.runs !== null && newest !== undefined && !rewound.follows(open.kind))
        if (JSON.stringify(open.runs.slice(0, newest.length)) !== JSON.stringify(newest)) readHistory(open.kind, false);
    const failers: Record<string, string | null> = {};
    for (const kind of page.items) {
        const run = kind.in_flight?.retry_at == null ? undefined : kind.in_flight.run;
        // The chain may be another since the run began: a plugin removed meanwhile may be the one that failed it.
        if (run !== undefined && runs[kind.kind]?.some((each) => each.id === run) === true)
            failers[kind.kind] = failerOf(runs[kind.kind]!, run);
    }
    if (JSON.stringify(failers) !== JSON.stringify(retryFailers.value)) retryFailers.value = failers;
}

/**
 * A kind's newest run, one page of one at a time, and the one before it while what was read decides the state of no
 * plugin of its chain (a run still running, one a plugin skipped), up to a few: never the kind's whole history, which
 * its History reads.
 */
async function newestRuns(kind: SubscriptionKind): Promise<SubscriptionRun[]> {
    const runs: SubscriptionRun[] = [];
    let cursor: string | null = null;
    do {
        const asked: { kind: string; limit: number; cursor?: string } =
            cursor === null ? { kind: kind.kind, limit: 1 } : { kind: kind.kind, limit: 1, cursor };
        const page: Page<SubscriptionRun> = await here().api.call<Page<SubscriptionRun>>('subscription.runs', asked);
        runs.push(...page.items);
        cursor = page.next_cursor;
    } while (cursor !== null && runs.length < fewRuns && !knownEnough(runs, kind.chain));
    return runs;
}

/**
 * Reads the desktop's catalog, then, one at a time, the description of each package the release publishes and is not
 * installed, and of each entry coming soon while Coming soon is ticked. A refusal (the catalog cannot be reached, say) is
 * kept in its place, and the list is drawn as it is.
 */
async function readCatalog(): Promise<void> {
    const mine = ++catalogReads;
    const { catalog: read } = acts();
    if (read === null) return;
    let answer: Awaited<ReturnType<typeof read>>;
    try {
        answer = await read();
    } catch (error) {
        if (mine === catalogReads) catalog.value = { refused: messageOf(error) };
        return;
    }
    if (mine !== catalogReads) return;
    if (refused(answer)) {
        catalog.value = { refused: answer.error.message };
        return;
    }
    catalog.value = { read: answer };
    await describe('not_installed');
    if (ticked.value.has('coming_soon')) await describe('coming_soon');
}

/**
 * Asks the desktop, one at a time, the description of each row of one kind that the catalog holds and whose description
 * is not known yet (`jason plugin info`): what the catalog's list does not carry. A description once read is kept. It
 * is asked for a plugin removed while the console runs too, whose own manifest's stands in only until it comes.
 */
async function describe(at: 'not_installed' | 'coming_soon'): Promise<void> {
    const mine = mounts;
    const { info } = acts();
    const read = catalogRead();
    if (info === null || read === null) return;
    for (const { id } of allRows().filter((each) => each.at === at)) {
        if (
            descriptions.value[id] !== undefined ||
            describing.has(id) ||
            unasked.has(id) ||
            !read.plugins.some((each) => each.id === id)
        )
            continue;
        describing.add(id);
        const described = await info(id).catch(() => null);
        describing.delete(id);
        if (mine !== mounts) return;
        if (described !== null && !refused(described) && described.description !== '')
            descriptions.value = { ...descriptions.value, [id]: described.description };
        else unasked.add(id);
    }
}

/** The visit an act was made in: whether it is still the one shown, and, for an act that moves the page, the move. */
type Visit = { here: () => boolean; moved: () => void };

/**
 * Runs one act of the page's: one at a time, its refusal said, and what it says after it, both only in the visit it was
 * made in: an act that answers after the person went to another page, or Back to the list, says nothing there.
 */
async function run(key: string, work: (visit: Visit) => Promise<string | null>): Promise<void> {
    if (busy.value !== null) return;
    busy.value = key;
    failure.value = null;
    said.value = null;
    let made = visits;
    const visit: Visit = { here: () => made === visits, moved: () => (made = visits) };
    try {
        const done = await work(visit);
        if (visit.here()) said.value = done;
    } catch (error) {
        if (visit.here()) failure.value = messageOf(error);
    } finally {
        busy.value = null;
    }
}

/**
 * Runs a change of the plugins the runtime answers with the registry. Where it answered, that answer is what the runtime
 * holds; where it did not (a refused reload is `409 plugin_reload_rejected`, a refusal and no registry), `plugin.list` is
 * read again before the refusal is said, so the header says what the runtime holds now and each reason it gave.
 */
async function changing(work: () => Promise<string | null>): Promise<string | null> {
    let answered = false;
    try {
        const done = await work();
        answered = true;
        return done;
    } finally {
        if (!answered) await readUnavailable(here().api);
    }
}

const page = (id?: string) => here().dock.page({ screen: 'plugins', ...(id === undefined ? {} : { id }) });

define('plugins.open', ([id]) => {
    if (typeof id === 'string') {
        history.value = null;
        rewind.value = null;
        removing.value = null;
        allKinds.value = false;
        page(id);
    }
});
define('plugins.back', () => page());
define(
    'plugins.reload',
    () =>
        void run('reload', () =>
            changing(async () => {
                pluginRegistry.value = await here().api.call<PluginRegistry>('plugin.reload', {}, 'write');
                return t('plugins.reload.done');
            }),
        ),
);
define('plugins.grant', ([id, capability, entry, grant]) => {
    if (typeof id !== 'string' || typeof capability !== 'string' || typeof entry !== 'string') return;
    const body: PluginGrantRequest = { plugin_id: id, capability, entry };
    void run(`grant:${capability}:${entry}`, () =>
        changing(async () => {
            pluginRegistry.value = await here().api.call<PluginRegistry>(
                grant === true ? 'plugin.grant' : 'plugin.revoke',
                body,
                'write',
            );
            return null;
        }),
    );
});
/** Allow all grants every kind by the star; Take back all takes back the star and each kind allowed by itself. */
define('plugins.kinds', ([id, allow]) => {
    const plugin = pluginRegistry.value?.plugins.find((each) => each.id === id);
    const kinds = plugin === undefined ? undefined : askedOf(plugin).find((each) => each.kinds !== undefined)?.kinds;
    if (typeof id !== 'string' || kinds === undefined) return;
    const entries = allow === true ? ['*'] : [...(kinds.star ? ['*'] : []), ...kinds.own];
    void run(`kinds:${id}`, () =>
        changing(async () => {
            for (const entry of entries)
                pluginRegistry.value = await here().api.call<PluginRegistry>(
                    allow === true ? 'plugin.grant' : 'plugin.revoke',
                    { plugin_id: id, capability: 'subscriptions', entry } satisfies PluginGrantRequest,
                    'write',
                );
            return null;
        }),
    );
});
define('plugins.switch', ([id, on]) => {
    if (typeof id !== 'string') return;
    void run(`switch:${id}`, async () => {
        const answer = await here().api.call<NotificationsInfo>(
            on === true ? 'notification.enable' : 'notification.disable',
            { channel: id },
            'write',
        );
        shell.patchNotifications(answer);
        return null;
    });
});
/** The group of controls an act's button stands in: the setting's row, or the binding's form. */
const groupOf = (element: Element, selector: string): HTMLElement | null => element.closest<HTMLElement>(selector);

function setConfig(id: string, key: string, value: string, label: string, field: HTMLInputElement | null): void {
    const body: PluginSetConfigRequest = { plugin_id: id, key, value };
    void run(`config:${key}`, async (visit) => {
        pluginRegistry.value = await here().api.call<PluginRegistry>('plugin.set_config', body, 'write');
        drafts.delete(draftKey(id, `setting:${key}`));
        if (field !== null) field.value = '';
        const host = hostOf(value);
        const plugin = pluginRegistry.value.plugins.find((each) => each.id === id);
        // Only in the visit the address was saved in, on that plugin's page.
        if (host !== null && plugin?.capabilities.any_granted_host === true && visit.here())
            typedHost.value = { id, host };
        return t('plugins.settings.saved', { label });
    });
}

/** The host of an address, with its port, as the browser reads the address; null for a value that is no address. */
function hostOf(value: string): string | null {
    try {
        const url = new URL(value);
        return (url.protocol === 'https:' || url.protocol === 'http:') && url.host !== '' ? url.host : null;
    } catch {
        return null;
    }
}
define('plugins.setConfig', ([id, key, label], element) => {
    if (typeof id !== 'string' || typeof key !== 'string' || typeof label !== 'string') return;
    // The value is read from its field at the press; only its draft is kept, in memory for the visit, and in no signal.
    const field = groupOf(element, '[role="group"]')?.querySelector<HTMLInputElement | HTMLSelectElement>(
        '[data-setting]',
    );
    if (!field) return;
    if (field.value === '') {
        if (busy.value !== null) return;
        failure.value = null;
        said.value = t(
            field instanceof HTMLSelectElement ? 'plugins.settings.chooseFirst' : 'plugins.settings.typeFirst',
            {
                label,
            },
        );
        return;
    }
    setConfig(id, key, field.value, label, field instanceof HTMLInputElement ? field : null);
});
/** What the person types in a setting's or a binding's field, kept for the visit, so a repaint keeps it. */
define('plugins.draft', ([id, field], element) => {
    if (typeof id !== 'string' || typeof field !== 'string') return;
    if (!(element instanceof HTMLInputElement || element instanceof HTMLSelectElement)) return;
    if (element.value === '') drafts.delete(draftKey(id, field));
    else drafts.set(draftKey(id, field), element.value);
});
/** What the person types in the field for a host of their own, kept for the visit, so a repaint keeps it. */
define('plugins.ownHostInput', ([id], element) => {
    if (typeof id === 'string' && element instanceof HTMLInputElement) typedHost.value = { id, host: element.value };
});
/** Allow a host of your own: the host as typed, for the runtime to take or refuse; the page holds no rule of its own. */
define('plugins.grantOwnHost', ([id], element) => {
    if (typeof id !== 'string') return;
    const field = groupOf(element, '[role="group"]')?.querySelector<HTMLInputElement>('[data-own-host]');
    if (!field || field.value === '') return;
    const body: PluginGrantRequest = { plugin_id: id, capability: 'http', entry: field.value };
    void run(`grant:http:own`, () =>
        changing(async () => {
            pluginRegistry.value = await here().api.call<PluginRegistry>('plugin.grant', body, 'write');
            return null;
        }),
    );
});
define('plugins.setValue', ([id, key, value, label]) => {
    if (typeof id === 'string' && typeof key === 'string' && typeof value === 'string' && typeof label === 'string')
        setConfig(id, key, value, label, null);
});
define('plugins.unsetConfig', ([id, key, label]) => {
    if (typeof id !== 'string' || typeof key !== 'string' || typeof label !== 'string') return;
    const body: PluginUnsetConfigRequest = { plugin_id: id, key };
    void run(`config:${key}`, async () => {
        pluginRegistry.value = await here().api.call<PluginRegistry>('plugin.unset_config', body, 'write');
        return t('plugins.settings.cleared', { label });
    });
});
/** Drops what was typed in a channel's binding fields. */
function dropBinding(id: string): void {
    for (const key of [...drafts.keys()]) if (key.startsWith(draftKey(id, 'binding:'))) drafts.delete(key);
}
/** Change on a named channel: its fields, empty, since the runtime never answers what a binding holds. */
define('plugins.channelChange', ([id]) => {
    if (typeof id !== 'string') return;
    dropBinding(id);
    changingChannel.value = id;
});
define('plugins.channelKeep', ([id]) => {
    if (typeof id === 'string') dropBinding(id);
    changingChannel.value = null;
});
/** Names a plugin as a channel with the binding typed, for the first time or again; its switch is left as it stands. */
define('plugins.name', ([id], element) => {
    if (typeof id !== 'string') return;
    const again = changingChannel.value === id;
    const form = groupOf(element, '[data-binding-form]');
    const binding: Record<string, string> = {};
    for (const field of form?.querySelectorAll<HTMLInputElement | HTMLSelectElement>('[data-binding]') ?? [])
        if (field.value !== '') binding[field.dataset['binding']!] = field.value;
    const body: NotificationNameRequest = { channel: id, binding };
    void run(`name:${id}`, async () => {
        shell.patchNotifications(await here().api.call<NotificationsInfo>('notification.name', body, 'write'));
        dropBinding(id);
        if (changingChannel.value === id) changingChannel.value = null;
        return t(again ? 'plugins.channel.changed' : 'plugins.channel.named');
    });
});
define('plugins.test', ([id]) => {
    if (typeof id !== 'string') return;
    const body: NotificationTestRequest = { channel: id };
    void run(`test:${id}`, async () => {
        const answer = await here().api.call<NotificationTestResponse>('notification.test', body, 'write');
        const outcome = answer.channel;
        testsSent++;
        const next = new Map(testedChannels.value);
        next.set(id, {
            outcome: outcome.outcome,
            code: outcome.code ?? null,
            reason: outcome.reason ?? null,
            at: new Date().toISOString(),
            test: true,
        });
        testedChannels.value = next;
        return null;
    });
});
define('plugins.history', ([kind]) => {
    if (typeof kind !== 'string') return;
    if (history.value?.kind === kind) {
        history.value = null;
        return;
    }
    history.value = { kind, runs: null };
    readHistory(kind);
});
/**
 * Reads a kind's runs whole for its History, drawn as it was until they come. A refusal closes it and is said only where
 * the person pressed History (`asked`).
 */
function readHistory(kind: string, asked = true): void {
    const made = visits;
    void here()
        .api.call<Page<SubscriptionRun>>('subscription.runs', { kind })
        .then((answer) => {
            if (history.value?.kind === kind) history.value = { kind, runs: answer.items };
        })
        .catch((error: unknown) => {
            if (asked && history.value?.kind === kind) {
                history.value = null;
                if (made === visits) failure.value = messageOf(error);
            }
        });
}
define('plugins.allKinds', () => (allKinds.value = !allKinds.value));
/** A filter of the list ticked or not; Coming soon ticked has the descriptions of what is coming read. */
define('plugins.filter', ([filter], element) => {
    if (typeof filter !== 'string' || !(element instanceof HTMLInputElement)) return;
    const known = listFilters.find((each) => each === filter);
    if (known === undefined) return;
    const next = new Set(ticked.value);
    if (element.checked) next.add(known);
    else next.delete(known);
    ticked.value = next;
    if (known === 'coming_soon' && element.checked) void describe('coming_soon');
});
/** The quiet line under the list: Coming soon ticked, as its filter would. */
define('plugins.showSoon', () => {
    ticked.value = new Set([...ticked.value, 'coming_soon']);
    void describe('coming_soon');
});
/** The words typed in the list's search: the rows are narrowed as they are typed, and nothing is asked. */
define('plugins.search', (_args, element) => {
    if (element instanceof HTMLInputElement) searched.value = element.value;
});
define('plugins.rewindAsk', () => {
    rewind.value = { kind: '', since: '' };
});
define('plugins.rewindCancel', () => (rewind.value = null));
define('plugins.rewindKind', (_args, element) => {
    if (rewind.value && element instanceof HTMLSelectElement) rewind.value = { ...rewind.value, kind: element.value };
});
define('plugins.rewindSince', (_args, element) => {
    if (rewind.value && element instanceof HTMLInputElement) rewind.value = { ...rewind.value, since: element.value };
});
/** Sends one kind's earlier lines again, the kind the person chose: never every kind at once. */
define('plugins.rewind', () => {
    const asked = rewind.value;
    if (asked === null || asked.kind === '' || !/^\d{4}-\d{2}-\d{2}$/.test(asked.since)) return;
    const since = startOfDay(asked.since);
    void run('rewind', async (visit) => {
        const answer = await here().api.call<SubscriptionKind>(
            'subscription.rewind',
            { kind: asked.kind, since },
            'write',
        );
        subscribedKinds.value = subscribedKinds.value.map((each) => (each.kind === answer.kind ? answer : each));
        rewind.value = null;
        forgetRuns(answer.kind);
        if (visit.here()) rewound.start(answer.kind);
        return t('plugins.rewind.done', { kinds: kindWords(asked.kind) });
    });
});
/** What a package act did, with the word that the runtime was not running and loads it at its next start. */
const loaded = (load: string | undefined, done: string): string =>
    load === 'at_next_start' ? `${done} ${t('plugins.act.atNextStart')}` : done;

define('plugins.install', ([id]) => {
    const install = acts().install;
    if (typeof id !== 'string' || install === null) return;
    void run(`install:${id}`, async () => {
        try {
            const answer = await install(id);
            if (refused(answer)) throw new Error(answer.error.message);
            if (answer.error !== undefined) throw new Error(answer.error.message);
            return loaded(answer.load, t('plugins.install.done'));
        } finally {
            await readPlugins({ catalog: true });
        }
    });
});
/** Brings one plugin, or every one, to the release's version: a package that could not be is said as a failure. */
define('plugins.update', ([id]) => {
    const update = acts().update;
    if (update === null) return;
    void run(`update:${typeof id === 'string' ? id : 'all'}`, async () => {
        try {
            const answer = await update(typeof id === 'string' ? id : undefined);
            if (refused(answer)) throw new Error(answer.error.message);
            const failed = answer.plugins.filter((each) => each.state === 'failed');
            const why = [
                ...(failed.length === 0
                    ? []
                    : [
                          t('plugins.update.failed', {
                              what: joined(
                                  failed.map((each) =>
                                      each.reason === null ? each.id : `${each.id} (${each.reason})`,
                                  ),
                              ),
                          }),
                      ]),
                ...(answer.error === undefined ? [] : [answer.error.message]),
            ];
            if (why.length > 0) throw new Error(why.join(' '));
            return loaded(answer.load, t('plugins.update.done'));
        } finally {
            await readPlugins({ catalog: true });
        }
    });
});
/**
 * Whether this release publishes no package of this id, so a removal cannot be put back from the page: only where the
 * runtime says what the release publishes, since an earlier one says nothing of it.
 */
function unpublished(id: string): boolean {
    const released = shell.info.value?.released_plugins ?? null;
    return released !== null && !released.some((each) => each.id === id);
}
define('plugins.removeAsk', ([id]) => {
    if (typeof id === 'string') removing.value = id;
});
define('plugins.removeCancel', () => (removing.value = null));
/** Takes a package off: once it is gone, it says so, with the runtime's refusal of the reload beside it where it refused. */
define('plugins.remove', ([id]) => {
    const remove = acts().remove;
    if (typeof id !== 'string' || remove === null) return;
    const own = unpublished(id);
    void run(`remove:${id}`, async (visit) => {
        try {
            const answer = await remove(id);
            if (refused(answer)) throw new Error(answer.error.message);
            if (!answer.removed) throw new Error(answer.error?.message ?? t('plugins.act.refused'));
            removing.value = null;
            // A removal made on the plugin's page moves to the list, which says what it did: the one act said there. One
            // made on the list stays there.
            if (visit.here() && route.value.screen === 'plugins' && route.value.id !== undefined) {
                page();
                visit.moved();
            }
            if (answer.error !== undefined && visit.here())
                failure.value = t('plugins.remove.notLoaded', { reason: answer.error.message });
            return loaded(answer.load, t(own ? 'plugins.remove.doneOwn' : 'plugins.remove.done'));
        } finally {
            await readPlugins({ catalog: false });
        }
    });
});

/** A day the person chose, as the moment it starts on their clock, with its offset: what `subscription.rewind` takes. */
function startOfDay(day: string): string {
    const [year, month, date] = day.split('-').map(Number) as [number, number, number];
    const start = new Date(year, month - 1, date);
    const minutes = -start.getTimezoneOffset();
    if (minutes === 0) return `${day}T00:00:00Z`;
    const sign = minutes > 0 ? '+' : '-';
    const abs = Math.abs(minutes);
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${day}T00:00:00${sign}${pad(Math.floor(abs / 60))}:${pad(abs % 60)}`;
}

// ---------------------------------------------------------------------------------------------------------------------
// Words

const zone = (): string => Intl.DateTimeFormat().resolvedOptions().timeZone;

const kindKey = (kind: string): MessageKey =>
    kind === 'notification'
        ? 'plugins.kind.notification'
        : kind === 'subscriber'
          ? 'plugins.kind.subscriber'
          : 'plugins.kind.provider';

const stateWords: Readonly<Record<PluginState, MessageKey>> = {
    needs_setup: 'plugins.state.needsSetup',
    cannot_deliver: 'plugins.state.cannotDeliver',
    unavailable: 'plugins.state.unavailable',
    off: 'plugins.state.off',
    working: 'plugins.state.working',
};

const tones: Readonly<Record<PluginState, string>> = {
    needs_setup: 'amber',
    cannot_deliver: 'red',
    unavailable: 'red',
    off: 'gray',
    working: 'green',
};

const knownKinds: Readonly<Record<string, MessageKey>> = {
    message_sent_observed: 'plugins.fact.message_sent_observed',
    provider_send_observed: 'plugins.fact.provider_send_observed',
    message_bounce_observed: 'plugins.fact.message_bounce_observed',
    inbound_reply_observed: 'plugins.fact.inbound_reply_observed',
    reply_classified: 'plugins.fact.reply_classified',
    suppression_added: 'plugins.fact.suppression_added',
};

/** A journal kind as a person reads it where the page knows it; else its own name. */
export const kindWords = (kind: string): string => {
    const key = knownKinds[kind];
    return key === undefined ? kind : t(key);
};

const starWords: Readonly<Record<Exclude<Capability, 'subscriptions' | 'files'>, MessageKey>> = {
    http: 'plugins.ask.star.http',
    exec: 'plugins.ask.star.exec',
    api: 'plugins.ask.star.api',
    env: 'plugins.ask.star.env',
};

function askedWords(asked: Asked): { title: string; hint: string | null } {
    if (asked.kinds !== undefined)
        return {
            title:
                asked.kinds.requested.length === 1
                    ? t('plugins.ask.subscription', { fact: kindWords(asked.kinds.requested[0]!) })
                    : t('plugins.ask.kinds', { n: String(asked.kinds.requested.length) }),
            hint: null,
        };
    if (asked.entry === '*' && asked.capability !== 'files' && asked.capability !== 'subscriptions')
        return {
            title: t('plugins.ask.star', { what: t(starWords[asked.capability]) }),
            hint: t('plugins.ask.starHint'),
        };
    switch (asked.capability) {
        case 'http':
            return {
                title: t('plugins.ask.http', { host: asked.entry }),
                hint: asked.beyond
                    ? t('plugins.ask.httpBeyond')
                    : asked.instead !== undefined
                      ? t('plugins.ask.httpInstead', { hosts: joined(asked.instead) })
                      : null,
            };
        case 'exec':
            return { title: t('plugins.ask.exec', { program: asked.entry }), hint: null };
        case 'api':
            return {
                title:
                    asked.entry === 'read' ? t('plugins.ask.apiRead') : t('plugins.ask.api', { family: asked.entry }),
                hint: asked.entry === 'read' ? t('plugins.ask.apiReadHint') : null,
            };
        case 'subscriptions':
            return { title: t('plugins.ask.subscription', { fact: kindWords(asked.entry) }), hint: null };
        case 'env':
            return { title: t('plugins.ask.env', { name: asked.entry }), hint: t('plugins.ask.envHint') };
        case 'files':
            return { title: t('plugins.ask.files'), hint: t('plugins.ask.filesHint') };
    }
}

/** Whether a plugin takes its address as a setting, so the host to allow is that of the address the person saved. */
const addressed = (plugin: ListedPlugin): boolean => {
    const declared = declaredOf(plugin);
    return declared === null || declared.some((each) => !isOption(each.entry));
};

function missingWords(missing: LeftToDo, plugin: ListedPlugin): string {
    if (missing.what === 'more') return t('plugins.missing.more', { n: String(missing.count) });
    if (missing.what === 'setting') return t('plugins.missing.setting', { label: missing.label });
    if (missing.what === 'channel') return t('plugins.missing.channel');
    const asked = missing.asked;
    if (asked.kinds !== undefined)
        return asked.kinds.requested.length === 1
            ? t('plugins.missing.subscription', { fact: kindWords(asked.kinds.requested[0]!) })
            : t('plugins.missing.kinds', { n: String(asked.kinds.requested.length) });
    switch (asked.capability) {
        case 'http':
            return asked.own !== true
                ? t('plugins.missing.http', { host: asked.entry })
                : asked.orFile === true
                  ? t('plugins.missing.ownHostOrFile')
                  : addressed(plugin) || (plugin.capabilities.http?.requested.length ?? 0) === 0
                    ? t('plugins.missing.ownHost')
                    : t('plugins.missing.ownServer', { hosts: joined(plugin.capabilities.http!.requested) });
        case 'exec':
            return t('plugins.missing.exec', { program: asked.entry });
        default:
            return t('plugins.missing.api', { family: asked.entry });
    }
}

const nameOfId = (id: string): string => {
    const found = pluginRegistry.value?.plugins.find((each) => each.id === id);
    return found === undefined ? id : nameOf(found);
};

/** A run tried again for another plugin of the chain, or for one not known, as this plugin's page says it. */
function sharedWords(shared: NonNullable<Standing['shared']>, now: Date): string {
    const words = { fact: kindWords(shared.kind), when: shared.at === null ? '' : relative(new Date(shared.at), now) };
    return shared.by === null
        ? t('plugins.line.retryingShared', words)
        : t('plugins.line.retryingOther', { ...words, name: nameOfId(shared.by) });
}

/** What the list's one line says of an installed plugin, under its description. */
function lineOf(facts: PluginFacts, standing: Standing, now: Date): string {
    switch (standing.state) {
        case 'needs_setup':
            return t('plugins.line.needsSetup', {
                what: joined(leftToDo(standing.missing).map((each) => missingWords(each, facts.plugin))),
            });
        case 'cannot_deliver': {
            const why = standing.undelivered;
            if (why?.what === 'binding')
                return t('plugins.line.binding', { detail: why.detail ?? t('plugins.line.noDetail') });
            if (why?.what === 'retrying')
                return t('plugins.line.retrying', {
                    fact: kindWords(why.kind),
                    when: why.at === null ? '' : relative(new Date(why.at), now),
                });
            if (why?.what === 'run_failed')
                return why.at === null
                    ? t('plugins.line.runFailedNoWhen', { fact: kindWords(why.kind), reason: why.reason })
                    : t('plugins.line.runFailed', {
                          fact: kindWords(why.kind),
                          when: when(new Date(why.at), now, zone()),
                          reason: why.reason,
                      });
            const reason = why?.what === 'failed' && why.reason !== null ? why.reason : t('plugins.line.noDetail');
            return why?.what === 'failed' && why.at !== null
                ? t('plugins.line.failed', { when: when(new Date(why.at), now, zone()), reason })
                : t('plugins.line.failedNoWhen', { reason });
        }
        case 'unavailable':
            return standing.problems[0] ?? t('plugins.line.noDetail');
        case 'off':
            if (standing.notificationsOff) return t('plugins.line.notificationsOff');
            return standing.undelivered?.what === 'binding'
                ? t('plugins.line.offBinding', {
                      detail: standing.undelivered.detail ?? t('plugins.line.noDetail'),
                  })
                : t('plugins.line.off');
        case 'working':
            if (standing.shared !== null) return sharedWords(standing.shared, now);
            return standing.stopped === null
                ? workingLine(facts, now)
                : t('plugins.line.stopped', {
                      name: nameOfId(standing.stopped.by),
                      fact: kindWords(standing.stopped.kind),
                  });
    }
}

function workingLine(facts: PluginFacts, now: Date): string {
    const { plugin, channel, kinds } = facts;
    if (plugin.kind === 'notification')
        return channel?.outcome === 'delivered' && channel.at !== null
            ? t('plugins.line.delivered', { when: when(new Date(channel.at), now, zone()) })
            : t('plugins.line.nothingSent');
    if (plugin.kind === 'subscriber') {
        // The kinds the person allowed, which are the ones it is told about, not all its manifest asks for.
        const told = askedOf(plugin).find((each) => each.kinds !== undefined)?.kinds?.granted.length ?? 0;
        const waiting = kinds.reduce((sum, kind) => sum + kind.lag, 0);
        return waiting === 0
            ? t(told === 1 ? 'plugins.line.writes.one' : 'plugins.line.writes.many', { n: String(told) })
            : t(told === 1 ? 'plugins.line.writesWaiting.one' : 'plugins.line.writesWaiting.many', {
                  n: String(told),
                  waiting: String(waiting),
              });
    }
    return t('plugins.line.performs', { n: String(plugin.operations.length) });
}

/** What a row says while an act on it runs; null while none does. */
function runningOn(row: ListRow): string | null {
    const key = busy.value;
    if (key === null) return null;
    if (key === `install:${row.id}`) return t('plugins.busy.install');
    if (key === `remove:${row.id}`) return t('plugins.busy.remove');
    if (key === `update:${row.id}` || (key === 'update:all' && row.at === 'installed' && row.standing.update !== null))
        return t('plugins.busy.update');
    return null;
}

/**
 * A row's acts, each in a cell of its own, which every row draws, empty where it has no such act, so the main act stands
 * in one column at one width: the main one (Fix, Set up and Open open the plugin's page; Update and Install ask the
 * desktop), then Update as a quiet one where a row that waits on the person has one, then Remove, quiet, on every
 * installed row. While an act runs, the acts that ask anything wait.
 */
function rowActs(row: ListRow): Html {
    const { install, update, remove } = acts();
    const pressing = busy.value !== null ? html`disabled` : null;
    const { main, update: second } = rowActsOf(row, update !== null);
    const open = act('plugins.open', row.id);
    const mainAct: Html | null =
        main === 'fix'
            ? html`<button class="btn" type="button" ${open}>${t('plugins.act.fix')}</button>`
            : main === 'set_up'
              ? html`<button class="btn p" type="button" ${open}>${t('plugins.act.setUp')}</button>`
              : main === 'open'
                ? html`<button class="btn" type="button" ${open}>${t('plugins.act.open')}</button>`
                : main === 'update'
                  ? html`<button class="btn" type="button" ${pressing} ${act('plugins.update', row.id)}>
                        ${t('plugins.act.update')}
                    </button>`
                  : main === 'install' && install !== null
                    ? html`<button class="btn" type="button" ${pressing} ${act('plugins.install', row.id)}>
                          ${t('plugins.act.install')}
                      </button>`
                    : null;
    // Where no desktop places a package, the command that does takes the acts' three columns: such a page has no Update
    // and no Remove to keep a column for.
    if (main === 'install' && install === null)
        return html`<div class="pl-act-main pl-act-command">
            <span class="pl-line"> ${t('plugins.catalog.command')} <code>jason plugin install ${row.id}</code> </span>
        </div>`;
    return html`<div class="pl-act-main">${mainAct}</div>
        <div class="pl-act-second">
            ${
                second
                    ? html`<button class="pl-quiet" type="button" ${pressing} ${act('plugins.update', row.id)}>
                          ${t('plugins.act.update')}
                      </button>`
                    : null
            }
        </div>
        <div class="pl-act-remove">
            ${
                row.at === 'installed' && remove !== null
                    ? html`<button class="pl-quiet" type="button" ${pressing} ${act('plugins.removeAsk', row.id)}>
                          ${t('plugins.act.remove')}
                      </button>`
                    : null
            }
        </div>`;
}

const pill = (standing: Standing): Html =>
    html`<span class="pillc ${tones[standing.state]}">${t(stateWords[standing.state])}</span>`;

/** The confirmation of a removal, the same on the list as on a plugin's page. */
function removeAsk(id: string, name: string): Html {
    return html`<div class="pl-confirm" role="group" aria-label="${t('plugins.remove.title', { name })}">
        <p>${t(unpublished(id) ? 'plugins.remove.askOwn' : 'plugins.remove.ask', { name })}</p>
        <div class="pl-acts">
            <button class="btn p" type="button" ${act('plugins.remove', id)}>${t('plugins.act.remove')}</button>
            <button class="btn" type="button" ${act('plugins.removeCancel')}>${t('plugins.act.cancel')}</button>
        </div>
    </div>`;
}

/**
 * The line under the header: how many plugins are loaded and since when, and whether the last reload was accepted. A
 * refused reload keeps the plugins loaded before it; a start that was refused has none to keep.
 */
function reloadLine(registry: PluginRegistry, now: Date): Html {
    const loaded = t(registry.plugins.length === 1 ? 'plugins.reload.loaded.one' : 'plugins.reload.loaded.many', {
        n: String(registry.plugins.length),
        ago: relative(new Date(registry.snapshot.loaded_at), now),
    });
    const last = registry.last_reload;
    if (last === null || last.activated)
        return html`<p class="pl-reload">${loaded} ${last === null ? null : t('plugins.reload.accepted')}</p>`;
    return html`<div class="note am" role="alert">
        <p>${registry.plugins.length === 0 ? t('plugins.reload.none') : `${loaded} ${t('plugins.reload.rejected')}`}</p>
        <ul class="pl-reasons">
            ${refusals(last).map((each) => html`<li>${each}</li>`)}
        </ul>
    </div>`;
}

function refusals(report: ReloadReport): string[] {
    return [
        ...report.candidates.flatMap((each) =>
            each.problems.map((problem) => `${each.id ?? each.directory}: ${problem.message}`),
        ),
        ...report.routes.map((each) => each.message),
        ...report.subscriptions.map((each) => each.message),
    ];
}

const notes = (): Html =>
    html`${failure.value === null ? null : html`<div class="note am" role="alert">${failure.value}</div>`}
    ${said.value === null ? null : html`<div class="note" role="status">${said.value}</div>`}`;

// ---------------------------------------------------------------------------------------------------------------------
// The list

/** The catalog as the desktop read it; null where it was not read, or could not be. */
const catalogRead = (): DesktopPluginCatalog | null =>
    catalog.value !== null && 'read' in catalog.value ? catalog.value.read : null;

/** The whole list, before the filters and the search: what is installed, what the release publishes, what is coming. */
const allRows = (): ListRow[] =>
    listOf(
        pluginFacts.value,
        shell.info.value?.released_plugins ?? null,
        catalogRead()?.plugins ?? null,
        descriptions.value,
        manifested.value,
    );

/** A kind as the list says it, the word a search finds it by; nothing for a kind the page has no word for. */
const kindWord = (kind: string): string =>
    kind === 'provider' || kind === 'notification' || kind === 'subscriber' ? t(kindKey(kind)) : '';

const filterWords: Readonly<Record<ListFilter, MessageKey>> = {
    needs_setup: 'plugins.filter.needsSetup',
    cannot_deliver: 'plugins.filter.cannotDeliver',
    update: 'plugins.filter.update',
    working: 'plugins.filter.working',
    not_installed: 'plugins.filter.notInstalled',
    coming_soon: 'plugins.filter.comingSoon',
};

const groupWords: Readonly<Record<ListGroup, MessageKey>> = {
    needs_you: 'plugins.group.needsYou',
    update: 'plugins.group.update',
    installed: 'plugins.group.installed',
    not_installed: 'plugins.group.notInstalled',
    coming_soon: 'plugins.group.comingSoon',
};

/**
 * One row of the list: its name, its description and one line under them, its kind, its chips alone, and its acts. The
 * line says what is left to do or what happened last, that a package is in this version, or, while an act on the row
 * runs, that it does. The description and the line are each cut where the row has no room, their whole text the title.
 */
function rowView(row: ListRow, now: Date): Html {
    const running = runningOn(row);
    // The name of an installed plugin opens its page.
    const name =
        row.at === 'installed'
            ? html`<button class="pl-link" type="button" ${act('plugins.open', row.id)}>${row.name}</button>`
            : row.name;
    const chips =
        row.at === 'installed'
            ? html`${pill(row.standing)}
              ${
                  row.standing.update === null
                      ? null
                      : html`<span class="pillc blue"
                            >${t('plugins.updateMark', { version: row.standing.update })}</span
                        >`
              }`
            : row.at === 'coming_soon'
              ? html`<span class="pillc gray">${t('plugins.state.comingSoon')}</span>`
              : null;
    const line =
        running ??
        (row.at === 'installed'
            ? lineOf(row.facts, row.standing, now)
            : row.at === 'not_installed'
              ? t('plugins.row.inRelease')
              : null);
    return html`<li
        class="pl-row"
        data-at="${row.at}"
        data-state="${row.at === 'installed' ? row.standing.state : row.at}"
    >
        <div class="pl-who">
            <span class="pl-mark" aria-hidden="true">${row.name.slice(0, 1).toUpperCase()}</span>
            <div class="pl-wrap">
                <div class="pl-name">${name}</div>
                ${row.description === null ? null : html`<div class="pl-desc" title="${row.description}">${row.description}</div>`}
                ${line === null ? null : html`<div class="pl-line" title="${line}" ${running === null ? null : html`role="status"`}>${line}</div>`}
            </div>
        </div>
        <div class="pl-kind">${row.kind === null ? null : kindWord(row.kind)}</div>
        <div class="pl-what">${chips}</div>
        ${rowActs(row)} ${row.at === 'installed' && removing.value === row.id ? removeAsk(row.id, row.name) : null}
    </li>`;
}

export function pluginsView(): Html {
    // The screen taken off clears the search and the filters (`followPlugins`), which asks for one more drawing with no
    // console behind it: nothing is drawn then.
    if (!mounted()) return html``;
    const at = route.value;
    const id = at.screen === 'plugins' ? at.id : undefined;
    if (id !== undefined) return pluginView(id);
    const registry = pluginRegistry.value;
    const now = new Date();
    const rows = allRows();
    const counts = countsOf(rows);
    const words = searchWords(searched.value);
    const shown = shownOf(rows, ticked.value, words, kindWord);
    const behind = rows.filter((each) => each.at === 'installed' && each.standing.update !== null).length;
    const update = acts().update;
    const pressing = busy.value !== null ? html`disabled` : null;
    // Whether the quiet Update keeps its column: by the whole list, never by the rows drawn, so a search or a filter moves
    // no button; and where no desktop places a package, for the command that stands across the acts' columns.
    const second = acts().install === null || rows.some((each) => rowActsOf(each, update !== null).update);
    const listed = catalog.value;
    // The coming-soon rows the list holds back while Coming soon is unticked, and that the words typed find.
    const hidden = ticked.value.has('coming_soon')
        ? 0
        : shownOf(rows, new Set<ListFilter>(['coming_soon']), words, kindWord).length;
    // Nothing else answers the search: the hidden rows that match are its answer.
    const onlyHidden = shown.length === 0 && words.length > 0 && hidden > 0;
    return html`<div class="pl-page">
        <header class="pl-head">
            <div>
                <h1>${t('plugins.title')}</h1>
                <p>${t('plugins.lede')}</p>
            </div>
        </header>
        <div class="pl-tools">
            <div class="pl-search">
                <input
                    id="pl-search"
                    class="inp"
                    type="search"
                    autocomplete="off"
                    spellcheck="false"
                    data-input="plugins.search"
                    aria-label="${t('plugins.search')}"
                    placeholder="${t('plugins.search.placeholder')}"
                    value="${searched.value}"
                />
            </div>
            <div class="pl-find">${pluginChatOffer()}</div>
        </div>
        <div class="pl-filterline">
            <div class="pl-filters" role="group" aria-label="${t('plugins.filters')}">
                ${listFilters.map(
                    (filter) =>
                        html`<label class="pl-filter">
                            <input
                                type="checkbox"
                                ${ticked.value.has(filter) ? html`checked` : null}
                                data-change="plugins.filter"
                                ${argsOf(filter)}
                            />
                            ${t(filterWords[filter])} <span class="pl-count">${counts[filter]}</span>
                        </label>`,
                )}
            </div>
            <div class="pl-acts">
                ${
                    update !== null && behind > 0
                        ? html`<button class="btn" type="button" ${pressing} ${act('plugins.update')}>
                              ${t('plugins.act.updateAll', { n: String(behind) })}
                          </button>`
                        : null
                }
                <button class="btn" type="button" ${pressing} ${act('plugins.reload')}>
                    ${t('plugins.act.reload')}
                </button>
            </div>
        </div>
        ${notes()}
        ${registry === null ? html`<div class="empty">${t('plugins.reading')}</div>` : reloadLine(registry, now)}
        ${
            registry === null
                ? null
                : html`<section
                      class="pl-card pl-list"
                      aria-label="${t('plugins.list')}"
                      ${second ? html`data-second` : null}
                  >
                      ${listGroups.map((group) => {
                          const inGroup = shown.filter((each) => groupOfRow(each) === group);
                          return inGroup.length === 0
                              ? null
                              : html`<h2 class="pl-group">${t(groupWords[group])}</h2>
                                    <ul class="pl-rows" aria-label="${t(groupWords[group])}">
                                        ${inGroup.map((each) => rowView(each, now))}
                                    </ul>`;
                      })}
                      ${
                          shown.length > 0 || onlyHidden
                              ? null
                              : html`<p class="pl-soon" role="status">
                                    ${
                                        rows.length === 0
                                            ? t('plugins.list.none')
                                            : words.length === 0
                                              ? t('plugins.filters.none')
                                              : t(
                                                    beginsForPlugin(here().desktop)
                                                        ? 'plugins.search.noneChat'
                                                        : 'plugins.search.none',
                                                    { text: searched.value.trim() },
                                                )
                                    }
                                </p>`
                      }
                      ${
                          hidden > 0
                              ? html`<p class="pl-soon" ${onlyHidden ? html`role="status"` : null}>
                                    ${
                                        onlyHidden
                                            ? t(hidden === 1 ? 'plugins.soon.matchOne' : 'plugins.soon.matchMany', {
                                                  n: String(hidden),
                                              })
                                            : t(hidden === 1 ? 'plugins.soon.one' : 'plugins.soon.many', {
                                                  n: String(hidden),
                                              })
                                    }
                                    <button class="pl-link" type="button" ${act('plugins.showSoon')}>
                                        ${t('plugins.soon.show')}
                                    </button>
                                </p>`
                              : null
                      }
                      ${
                          listed !== null && 'refused' in listed
                              ? html`<p class="pl-soon" data-catalog="unread">
                                    ${t('plugins.catalog.unread', { reason: listed.refused })}
                                </p>`
                              : null
                      }
                  </section>`
        }
    </div>`;
}

// ---------------------------------------------------------------------------------------------------------------------
// A plugin's own page

function pluginView(id: string): Html {
    const facts = pluginFacts.value.find((each) => each.plugin.id === id);
    const crumb = html`<nav class="pl-crumb" aria-label="${t('plugins.crumb')}">
        <button class="pl-link" type="button" ${act('plugins.back')}>${t('plugins.title')}</button>
        <span aria-hidden="true">/</span>
        <span>${facts === undefined ? id : nameOf(facts.plugin)}</span>
    </nav>`;
    if (facts === undefined)
        return html`<div class="pl-page">
            ${crumb}
            ${
                pluginRegistry.value === null
                    ? html`<div class="empty">${t('plugins.reading')}</div>`
                    : html`<div class="note am" role="alert">${t('plugins.gone', { id })}</div>`
            }
        </div>`;
    const { plugin } = facts;
    const standing = standingOf(facts);
    const name = nameOf(plugin);
    const guide = guideOf(facts, info.value?.runtime_version ?? null);
    const remove = acts().remove;
    const steps = standing.state === 'needs_setup';
    const options = optionsShown(facts) ? [(n: number | null) => optionsView(facts, n)] : [];
    const settings = settingsShown(facts) ? [(n: number | null) => settingsView(facts, n)] : [];
    const sections: ((n: number | null) => Html)[] =
        plugin.kind === 'subscriber'
            ? [(n) => writesView(facts, n), ...options, ...settings, (n) => accessView(facts, n)]
            : plugin.kind === 'notification'
              ? [
                    ...settings,
                    ...options,
                    (n) => accessView(facts, n),
                    (n) => channelView(facts, n),
                    (n) => checkView(facts, n),
                ]
              : [...settings, ...options, (n) => accessView(facts, n)];
    return html`<div class="pl-page">
        ${crumb}
        <header class="pl-head">
            <div>
                <div class="pl-title">
                    <h1>${name}</h1>
                    ${pill(standing)}
                </div>
                ${plugin.description === null ? null : html`<p>${plugin.description}</p>`}
                <p class="pl-meta">
                    ${t(kindKey(plugin.kind))} · ${t('plugins.version', { version: plugin.version })}
                    ${
                        guide.guide === null
                            ? null
                            : html`·
                                  <a href="${guide.guide}" target="_blank" rel="noreferrer">${t('plugins.guide')}</a>`
                    }
                    ${
                        guide.site === null
                            ? null
                            : html`· <a href="${guide.site}" target="_blank" rel="noreferrer">${t('plugins.site')}</a>`
                    }
                </p>
            </div>
            <div class="pl-acts">
                ${
                    remove === null
                        ? null
                        : html`<button
                              class="btn"
                              type="button"
                              ${busy.value !== null ? html`disabled` : null}
                              ${act('plugins.removeAsk', id)}
                          >
                              ${t('plugins.act.remove')}
                          </button>`
                }
            </div>
        </header>
        ${removing.value === id ? removeAsk(id, name) : null} ${notes()}
        ${
            standing.problems.length === 0
                ? null
                : html`<div class="note am" role="alert">${standing.problems.map((each) => html`<p>${each}</p>`)}</div>`
        }
        ${
            standing.undelivered === null
                ? null
                : html`<div class="note am" role="alert">
                      ${lineOf(facts, { ...standing, state: 'cannot_deliver' }, new Date())}
                  </div>`
        }
        ${
            standing.shared === null
                ? null
                : html`<div class="note" role="status">${sharedWords(standing.shared, new Date())}</div>`
        }
        ${standing.notificationsOff ? html`<div class="note" role="status">${t('plugins.line.notificationsOff')}</div>` : null}
        ${sections.map((section, at) => section(steps ? at + 1 : null))}
        <p class="pl-foot">${footWords(facts)}</p>
    </div>`;
}

function footWords(facts: PluginFacts): string {
    const digest = t('plugins.foot.digest', { digest: facts.plugin.digest.replace(/^sha256:/, '').slice(0, 12) });
    const released = facts.released;
    const standing =
        released === null
            ? t('plugins.foot.notReleased')
            : released.state === 'current'
              ? t('plugins.foot.current')
              : released.state === 'behind'
                ? t('plugins.foot.behind', { version: released.released.version })
                : t('plugins.foot.differs');
    return `${digest} · ${standing}`;
}

/** A section of a plugin's page: a card with its heading, numbered where the page is a list of steps. */
function card(key: string, title: string, hint: string | null, n: number | null, body: Html): Html {
    return html`<section class="pl-card" aria-labelledby="pl-s-${key}">
        <div class="pl-hd">
            ${n === null ? null : html`<span class="pl-num" aria-hidden="true">${n}</span>`}
            <h2 id="pl-s-${key}">${title}</h2>
            ${hint === null ? null : html`<span>${hint}</span>`}
        </div>
        ${body}
    </section>`;
}

/** The declared settings that are no option: an option takes only the texts it declares and stands under Options. */
const settingsOf = (declared: readonly DeclaredSetting[]): DeclaredSetting[] =>
    declared.filter((each) => !isOption(each.entry));

/** Whether a plugin's page has Settings: a placeholder until the runtime lists them, then unless every entry is an option. */
const settingsShown = (facts: PluginFacts): boolean => {
    const declared = declaredOf(facts.plugin);
    return declared === null || declared.length === 0 || settingsOf(declared).length > 0;
};

/**
 * The settings a plugin declares, from `plugin.list`'s `config` once the runtime gives it: each entry with its state and
 * its control, Not set in amber where the runtime says a required key it reads is missing. A placeholder until then.
 */
function settingsView(facts: PluginFacts, n: number | null): Html {
    const declared = declaredOf(facts.plugin);
    const name = nameOf(facts.plugin);
    if (declared === null)
        return card(
            'settings',
            t('plugins.settings'),
            null,
            n,
            html`<div class="pl-body" data-placeholder="settings">
                <p>${t('plugins.settings.placeholder', { name })}</p>
            </div>`,
        );
    if (declared.length === 0)
        return card(
            'settings',
            t('plugins.settings'),
            null,
            n,
            html`<p class="pl-body">
                ${
                    facts.plugin.config?.declared === null
                        ? t('plugins.settings.undeclared', { name })
                        : t('plugins.settings.none', { name })
                }
                ${
                    guideOf(facts, info.value?.runtime_version ?? null).guide === null
                        ? null
                        : html`<a
                              href="${guideOf(facts, info.value?.runtime_version ?? null).guide}"
                              target="_blank"
                              rel="noreferrer"
                              >${t('plugins.guide')}</a
                          >`
                }
            </p>`,
        );
    const settings = settingsOf(declared);
    const left = settings.filter((each) => each.missing).length;
    return card(
        'settings',
        t('plugins.settings'),
        left === 0 ? t('plugins.settings.complete') : t('plugins.settings.left', { n: String(left) }),
        n,
        html`${settings.map((each) => settingRow(facts.plugin.id, each))}`,
    );
}

/** Clear, for a value the settings file holds: one a granted variable gives is not the page's to clear. */
function clearOf(id: string, setting: DeclaredSetting, pressing: Html | null): Html | null {
    return setting.set && !setting.byVariable
        ? html`<button
              class="btn"
              type="button"
              ${pressing}
              ${act('plugins.unsetConfig', id, setting.writeKey, setting.entry.label)}
          >
              ${t('plugins.settings.clear')}
          </button>`
        : null;
}

/** A setting's label, whether it is required, its help and where its value comes from: the author's words, as text. */
function labelOf(setting: DeclaredSetting): Html {
    const { entry } = setting;
    return html`<div>
        <div>
            ${entry.label}${entry.required ? html` <span class="pl-hint">${t('plugins.settings.required')}</span>` : null}
        </div>
        ${entry.help === null ? null : html`<div class="pl-hint">${entry.help}</div>`}
        ${
            setting.byVariable && entry.variable !== null
                ? html`<div class="pl-hint">${t('plugins.settings.byVariable', { name: entry.variable })}</div>`
                : null
        }
    </div>`;
}

/**
 * One declared setting that is no option: whether a value is in force, and a field to give one. No value is ever shown,
 * a secret's included: none is read.
 */
function settingRow(id: string, setting: DeclaredSetting): Html {
    const { entry } = setting;
    const pressing = busy.value !== null ? html`disabled` : null;
    const fieldId = `pl-setting-${id}-${entry.key}`;
    const state = setting.set
        ? { words: t('plugins.settings.set'), tone: 'green' }
        : { words: t('plugins.settings.notSet'), tone: setting.missing ? 'amber' : 'gray' };
    return html`<div class="pl-line-row" role="group" aria-label="${entry.label}">
        ${labelOf(setting)}
        <span class="pillc ${state.tone}">${state.words}</span>
        <span class="pl-acts pl-field">
            <input
                id="${fieldId}"
                class="inp"
                type="${fieldOf(entry) === 'secret' ? 'password' : 'text'}"
                autocomplete="off"
                spellcheck="false"
                data-setting
                data-input="plugins.draft"
                ${argsOf(id, `setting:${setting.writeKey}`)}
                aria-label="${entry.label}"
                value="${draftOf(id, `setting:${setting.writeKey}`)}"
            />
            <button
                class="btn p"
                type="button"
                ${pressing}
                ${act('plugins.setConfig', id, setting.writeKey, entry.label)}
            >
                ${setting.set ? t('plugins.settings.replace') : t('plugins.settings.save')}
            </button>
        </span>
        ${clearOf(id, setting, pressing)}
    </div>`;
}

/** Whether a plugin's page has Options: a placeholder until the runtime lists settings, then where an entry has values. */
const optionsShown = (facts: PluginFacts): boolean => {
    const declared = declaredOf(facts.plugin);
    return declared === null || declared.some((each) => isOption(each.entry));
};

/**
 * The options a plugin offers: its declared settings that take only the texts they list (`values`), `["true","false"]` a
 * switch and any other list a choice, each where the runtime says it stands. A placeholder until the runtime lists
 * settings.
 */
function optionsView(facts: PluginFacts, n: number | null): Html {
    const declared = declaredOf(facts.plugin);
    if (declared === null)
        return card(
            'options',
            t('plugins.options'),
            null,
            n,
            html`<div class="pl-body" data-placeholder="options">
                <p>${t('plugins.options.placeholder', { name: nameOf(facts.plugin) })}</p>
            </div>`,
        );
    return card(
        'options',
        t('plugins.options'),
        null,
        n,
        html`${declared.filter((each) => isOption(each.entry)).map((each) => optionRow(facts.plugin.id, each))}`,
    );
}

/**
 * One option. The switch is on for "true" and off for "false" or for no value; a choice shows the text in force. A value
 * in force that is none of the declared texts reads "Set to something else", neither on nor off, and offers each text.
 */
function optionRow(id: string, setting: DeclaredSetting): Html {
    const { entry } = setting;
    const pressing = busy.value !== null ? html`disabled` : null;
    const stands = optionValueOf(setting);
    const values = entry.values ?? [];
    const choose = (value: string, words: string) =>
        html`<button
            class="btn"
            type="button"
            ${pressing}
            ${act('plugins.setValue', id, setting.writeKey, value, entry.label)}
        >
            ${words}
        </button>`;
    const wordsOf = (value: string) =>
        fieldOf(entry) === 'switch' ? t(value === 'true' ? 'plugins.settings.on' : 'plugins.settings.off') : value;
    if (stands.at === 'elsewhere')
        return html`<div class="pl-line-row" role="group" aria-label="${entry.label}" data-option="elsewhere">
            <div>
                ${labelOf(setting)}
                <div class="pl-hint">${t('plugins.settings.elsewhereHint')}</div>
            </div>
            <span class="pillc amber">${t('plugins.settings.elsewhere')}</span>
            <span class="pl-acts">${values.map((value) => choose(value, wordsOf(value)))}</span>
            ${clearOf(id, setting, pressing)}
        </div>`;
    if (fieldOf(entry) === 'switch') {
        const on = stands.at === 'value' && stands.value === 'true';
        return html`<div class="pl-line-row" role="group" aria-label="${entry.label}" data-option="switch">
            ${labelOf(setting)}
            <button
                class="btn"
                type="button"
                role="switch"
                aria-checked="${on ? 'true' : 'false'}"
                aria-label="${entry.label}"
                ${pressing}
                ${act('plugins.setValue', id, setting.writeKey, on ? 'false' : 'true', entry.label)}
            >
                ${on ? t('plugins.settings.on') : t('plugins.settings.off')}
            </button>
        </div>`;
    }
    const fieldId = `pl-setting-${id}-${entry.key}`;
    const current = stands.at === 'value' ? stands.value : null;
    // A pick not saved is a draft like a typed value: a repaint draws it again, and it goes at its save or the visit's end.
    const picked = draftOf(id, `setting:${setting.writeKey}`);
    const shown = values.includes(picked) ? picked : current;
    return html`<div class="pl-line-row" role="group" aria-label="${entry.label}" data-option="choice">
        ${labelOf(setting)}
        <span class="pillc ${current !== null ? 'green' : setting.missing ? 'amber' : 'gray'}">
            ${current ?? t('plugins.settings.notSet')}
        </span>
        <span class="pl-acts pl-field">
            <select
                id="${fieldId}"
                class="sel"
                data-setting
                data-input="plugins.draft"
                ${argsOf(id, `setting:${setting.writeKey}`)}
                aria-label="${entry.label}"
            >
                ${
                    // Until a value in the list is in force or picked, none is shown: the first is never chosen for the
                    // person, and Save never writes a value nobody picked.
                    shown === null || !values.includes(shown)
                        ? html`<option value="" selected>${t('plugins.settings.choose')}</option>`
                        : null
                }
                ${values.map(
                    (value) =>
                        html`<option value="${value}" ${value === shown ? html`selected` : null}>${value}</option>`,
                )}
            </select>
            <button
                class="btn p"
                type="button"
                ${pressing}
                ${act('plugins.setConfig', id, setting.writeKey, entry.label)}
            >
                ${t('plugins.settings.save')}
            </button>
        </span>
        ${clearOf(id, setting, pressing)}
    </div>`;
}

/** The pill of a row of Access: allowed, allowed by the star, allowed for some kinds, or not allowed. */
function accessPill(each: Asked): Html {
    const tone = each.granted ? 'green' : each.optional ? 'gray' : 'amber';
    const words =
        each.kinds !== undefined && !each.granted && each.kinds.granted.length > 0
            ? t('plugins.access.some', {
                  n: String(each.kinds.granted.length),
                  of: String(each.kinds.requested.length),
              })
            : rowActOf(each) === 'by_all'
              ? t('plugins.access.byAll')
              : each.granted
                ? t('plugins.access.allowed')
                : t('plugins.access.notAllowed');
    return html`<span class="pillc ${tone}">${words}</span>`;
}

/** The acts of a row of Access: Allow or Take back, Allow all and Take back all for the kinds, none under a star. */
function accessActs(id: string, each: Asked): Html | null {
    const pressing = busy.value !== null ? html`disabled` : null;
    const key = `grant:${each.capability}:${each.entry}`;
    if (each.kinds !== undefined) {
        const all = each.kinds.granted.length === each.kinds.requested.length;
        return html`<div class="pl-acts">
            ${
                all
                    ? null
                    : html`<button
                          class="btn ${each.optional ? '' : 'p'}"
                          type="button"
                          ${pressing}
                          data-key="${key}"
                          ${act('plugins.kinds', id, true)}
                      >
                          ${t('plugins.act.allowAll')}
                      </button>`
            }
            ${
                each.kinds.granted.length === 0
                    ? null
                    : html`<button class="btn" type="button" ${pressing} ${act('plugins.kinds', id, false)}>
                          ${t('plugins.act.takeBackAll')}
                      </button>`
            }
        </div>`;
    }
    switch (rowActOf(each)) {
        case 'in_settings':
            return html`<span class="pl-hint">${t('plugins.access.inSettings')}</span>`;
        case 'by_all':
            return null;
        case 'take_back':
            return html`<button
                class="btn"
                type="button"
                ${pressing}
                data-key="${key}"
                ${act('plugins.grant', id, each.capability, each.entry, false)}
            >
                ${t('plugins.act.takeBack')}
            </button>`;
        case 'allow':
            return html`<button
                class="btn ${each.optional ? '' : 'p'}"
                type="button"
                ${pressing}
                data-key="${key}"
                ${act('plugins.grant', id, each.capability, each.entry, true)}
            >
                ${t('plugins.act.allow')}
            </button>`;
    }
}

/**
 * Everything the manifest asks for, as sentences, each with its act: the kinds a plugin is told about as one row, a star
 * the person granted as a row of its own, and a host of the person's own beyond the declared ones as a row of its own.
 */
function accessView(facts: PluginFacts, n: number | null): Html {
    const asked = askedOf(facts.plugin);
    const id = facts.plugin.id;
    const needed = asked.filter((each) => !each.optional);
    const notAllowed = asked.filter((each) => !each.granted && !each.optional).length;
    const hint =
        asked.length === 0
            ? null
            : notAllowed === 0
              ? t('plugins.access.complete')
              : t('plugins.access.left', { n: String(notAllowed), of: String(needed.length) });
    return card(
        'access',
        t('plugins.access'),
        hint,
        n,
        asked.length === 0
            ? html`<p class="pl-body">${t('plugins.access.none', { name: nameOf(facts.plugin) })}</p>`
            : html`<p class="pl-body">${t('plugins.access.lede', { name: nameOf(facts.plugin) })}</p>
                  ${asked.map((each) => {
                      if (each.own === true) return ownHostRow(facts.plugin, each);
                      const words = askedWords(each);
                      return html`<div class="pl-line-row" role="group" aria-label="${words.title}">
                          <div class="pl-wrap">
                              <div>${words.title}</div>
                              ${words.hint === null ? null : html`<div class="pl-hint">${words.hint}</div>`}
                          </div>
                          ${accessPill(each)} ${accessActs(id, each)}
                      </div>`;
                  })}`,
    );
}

/**
 * The field for a host of the person's own, where the manifest says `any_granted_host`: the host as typed goes to
 * `plugin.grant`, which takes or refuses it. It holds the host of an address saved in this visit, and is empty on a later
 * one, since the runtime never answers a value: its help says which host to type.
 */
function ownHostRow(plugin: ListedPlugin, each: Asked): Html {
    const id = plugin.id;
    const title = t('plugins.ask.ownHost');
    const typed = typedHost.value?.id === id ? typedHost.value.host : '';
    const pressing = busy.value !== null ? html`disabled` : null;
    return html`<div class="pl-line-row" role="group" aria-label="${title}">
        <div class="pl-wrap">
            <div>${title}</div>
            ${each.orFile === true ? html`<div class="pl-hint">${t('plugins.ask.ownHostOrFile')}</div>` : null}
            <div class="pl-hint">${t(addressed(plugin) ? 'plugins.ask.ownHostHint' : 'plugins.ask.ownServerHint')}</div>
        </div>
        ${each.granted ? null : accessPill(each)}
        <span class="pl-acts pl-own">
            <input
                id="pl-own-host-${id}"
                class="inp"
                type="text"
                autocomplete="off"
                spellcheck="false"
                data-own-host
                data-input="plugins.ownHostInput"
                ${argsOf(id)}
                aria-label="${t('plugins.ask.ownHostField')}"
                value="${typed}"
            />
            <button
                class="btn ${each.granted || each.optional ? '' : 'p'}"
                type="button"
                ${pressing}
                ${act('plugins.grantOwnHost', id)}
            >
                ${t('plugins.act.allow')}
            </button>
        </span>
    </div>`;
}

/** A notification plugin's switch; where no channel names it yet, the form that names it, or its placeholder. */
function channelView(facts: PluginFacts, n: number | null): Html {
    const name = nameOf(facts.plugin);
    const channel = facts.channel;
    const title = t('plugins.channel', { name });
    if (channel === null && facts.plugin.config === undefined)
        return card(
            'channel',
            title,
            t('plugins.channel.notNamed'),
            n,
            html`<div class="pl-body" data-placeholder="channel">
                <p>${t('plugins.channel.placeholder', { name })}</p>
            </div>`,
        );
    if (channel === null) return card('channel', title, t('plugins.channel.notNamed'), n, namingView(facts));
    return card(
        'channel',
        title,
        channel.on ? t('plugins.channel.on') : t('plugins.channel.off'),
        n,
        html`<div class="pl-line-row">
                <div>
                    <div>${t('plugins.channel.send')}</div>
                    <div class="pl-hint">${t('plugins.channel.hint')}</div>
                </div>
                <button
                    class="btn"
                    type="button"
                    role="switch"
                    aria-checked="${channel.on ? 'true' : 'false'}"
                    aria-label="${t('plugins.channel.send')}"
                    ${busy.value !== null ? html`disabled` : null}
                    ${act('plugins.switch', facts.plugin.id, !channel.on)}
                >
                    ${channel.on ? t('plugins.channel.turnOff') : t('plugins.channel.turnOn')}
                </button>
            </div>
            ${changeView(facts)}`,
    );
}

/**
 * Change on a named channel, where its binding has a field: the fields it was named with, empty, with the sentence that
 * they replace what is set whole, and Save, which names it again. None where the runtime cannot name one.
 */
function changeView(facts: PluginFacts): Html | null {
    const id = facts.plugin.id;
    const fields = bindingFields(facts.plugin);
    if (fields.length === 0 || facts.plugin.config === undefined) return null;
    const pressing = busy.value !== null ? html`disabled` : null;
    if (changingChannel.value !== id)
        return html`<div class="pl-line-row">
            <div>
                <div>${t('plugins.channel.where')}</div>
                <div class="pl-hint">${t('plugins.channel.whereHint')}</div>
            </div>
            <button class="btn" type="button" ${pressing} ${act('plugins.channelChange', id)}>
                ${t('plugins.channel.change')}
            </button>
        </div>`;
    return html`<div class="pl-body" data-binding-form>
        <p>${t('plugins.channel.changeLede')}</p>
        ${bindingFieldsView(id, fields)}
        <div class="pl-acts">
            <button class="btn p" type="button" ${pressing} ${act('plugins.name', id)}>
                ${t('plugins.settings.save')}
            </button>
            <button class="btn" type="button" ${pressing} ${act('plugins.channelKeep', id)}>
                ${t('plugins.act.cancel')}
            </button>
        </div>
    </div>`;
}

/** A field for each text a channel's binding takes, with what is typed in it and its help. */
function bindingFieldsView(id: string, fields: readonly BindingField[]): Html {
    return html`<div class="pl-fields">
        ${fields.map((field) => {
            const fieldId = `pl-binding-${id}-${field.name}`;
            const slot = `binding:${field.name}`;
            const typed = draftOf(id, slot);
            const helpId = `${fieldId}-help`;
            const described = field.help === undefined ? null : html`aria-describedby="${helpId}"`;
            return html`<label for="${fieldId}"
                    >${field.label}${field.required ? html` <span class="pl-hint">${t('plugins.settings.required')}</span>` : null}</label
                >
                ${
                    field.values === null
                        ? html`<input
                              id="${fieldId}"
                              class="inp"
                              type="text"
                              autocomplete="off"
                              ${described}
                              data-binding="${field.name}"
                              data-input="plugins.draft"
                              ${argsOf(id, slot)}
                              value="${typed}"
                          />`
                        : html`<select
                              id="${fieldId}"
                              class="sel"
                              ${described}
                              data-binding="${field.name}"
                              data-input="plugins.draft"
                              ${argsOf(id, slot)}
                          >
                              <option value=""></option>
                              ${field.values.map(
                                  (value) =>
                                      html`<option value="${value}" ${value === typed ? html`selected` : null}>
                                          ${value}
                                      </option>`,
                              )}
                          </select>`
                }
                ${field.help === undefined ? null : html`<div class="pl-hint pl-field-help" id="${helpId}">${field.help}</div>`}`;
        })}
    </div>`;
}

/** The texts a channel's binding asks for, and the act that names the plugin as a channel with them. */
function namingView(facts: PluginFacts): Html {
    const id = facts.plugin.id;
    const fields = bindingFields(facts.plugin);
    return html`<div class="pl-body" data-binding-form>
        <p>${t('plugins.channel.nameLede', { name: nameOf(facts.plugin) })}</p>
        ${fields.length === 0 ? null : bindingFieldsView(id, fields)}
        <div>
            <button
                class="btn p"
                type="button"
                ${busy.value !== null ? html`disabled` : null}
                ${act('plugins.name', id)}
            >
                ${t('plugins.channel.name')}
            </button>
        </div>
    </div>`;
}

/** The last delivery's result, a person's test beside it where it is the newer, and the test's act. */
function checkView(facts: PluginFacts, n: number | null): Html {
    const channel = facts.channel;
    const now = new Date();
    const last = channel === null ? null : deliveryOf(channel, facts.tested ?? null);
    const at = last?.at == null ? null : when(new Date(last.at), now, zone());
    const reason = last?.reason ?? last?.code ?? t('plugins.line.noDetail');
    const sentence =
        last === null
            ? t('plugins.check.nothing')
            : last.outcome === 'delivered'
              ? t(last.test ? 'plugins.check.testDelivered' : 'plugins.check.delivered', { when: at ?? '' })
              : last.outcome === 'failed'
                ? at === null
                    ? t('plugins.check.failedNoWhen', { reason })
                    : t(last.test ? 'plugins.check.testFailed' : 'plugins.check.failed', { when: at, reason })
                : t(last.test ? 'plugins.check.testNotAttempted' : 'plugins.check.notAttempted', {
                      reason: last.reason ?? last.outcome,
                  });
    const testable = facts.plugin.config !== undefined;
    return card(
        'check',
        t('plugins.check'),
        null,
        n,
        html`<div class="pl-body">
            <p>${sentence}</p>
            ${
                testable
                    ? html`<div>
                          <button
                              class="btn"
                              type="button"
                              ${busy.value !== null || channel === null || changingChannel.value === facts.plugin.id ? html`disabled` : null}
                              ${act('plugins.test', facts.plugin.id)}
                          >
                              ${t('plugins.check.test')}
                          </button>
                      </div>`
                    : html`<p class="pl-hint" data-placeholder="test-message">${t('plugins.check.placeholder')}</p>`
            }
        </div>`,
    );
}

/**
 * What a subscriber writes: one row per kind it is told about, its state and its runs, the first few at once and the
 * rest behind See all, and its earlier facts sent again, one kind at a time.
 */
function writesView(facts: PluginFacts, n: number | null): Html {
    const id = facts.plugin.id;
    const kinds = facts.kinds;
    const waiting = kinds.reduce((sum, kind) => sum + kind.lag, 0);
    const shown = history.value;
    const asked = rewind.value;
    const now = new Date();
    const all = allKinds.value;
    const drawn = all ? kinds : kinds.slice(0, fewKinds);
    const stateOf = (kind: SubscriptionKind): { words: string; tone: string } =>
        kind.waiting_on.length > 0
            ? { words: t('plugins.writes.held'), tone: 'red' }
            : kind.in_flight?.retry_at != null
              ? retryingWords(kind, id)
              : kind.lag > 0
                ? { words: t('plugins.writes.waiting', { n: String(kind.lag) }), tone: 'amber' }
                : { words: t('plugins.writes.upToDate'), tone: 'green' };
    const body =
        kinds.length === 0
            ? html`<p class="pl-body">${t('plugins.writes.none')}</p>`
            : html`<div class="pl-table">
                      <table class="t">
                          <thead>
                              <tr>
                                  <th scope="col">${t('plugins.writes.when')}</th>
                                  <th scope="col">${t('plugins.writes.state')}</th>
                                  <th scope="col">${t('plugins.writes.last')}</th>
                                  <th scope="col">${t('plugins.writes.result')}</th>
                                  <th scope="col"><span class="pl-sr">${t('plugins.writes.acts')}</span></th>
                              </tr>
                          </thead>
                          <tbody>
                              ${drawn.map((kind) => {
                                  const state = stateOf(kind);
                                  const open = shown?.kind === kind.kind;
                                  const read = kindRuns.value[kind.kind];
                                  const last = read === undefined ? undefined : (read[0] ?? null);
                                  return html`<tr>
                                          <td>${kindWords(kind.kind)}</td>
                                          <td><span class="pillc ${state.tone}">${state.words}</span></td>
                                          <td>
                                              ${
                                                  last === undefined
                                                      ? null
                                                      : last === null
                                                        ? t('plugins.writes.never')
                                                        : when(new Date(last.ended_at ?? last.started_at), now, zone())
                                              }
                                          </td>
                                          <td>${last === undefined || last === null ? null : runWords(last, id)}</td>
                                          <td class="acts">
                                              <button
                                                  class="btn sm"
                                                  type="button"
                                                  aria-expanded="${open ? 'true' : 'false'}"
                                                  ${act('plugins.history', kind.kind)}
                                              >
                                                  ${t('plugins.writes.history')}
                                              </button>
                                          </td>
                                      </tr>
                                      ${
                                          open
                                              ? html`<tr class="pl-runs">
                                                    <td colspan="5">${runsView(shown.runs, id, now)}</td>
                                                </tr>`
                                              : null
                                      }`;
                              })}
                          </tbody>
                      </table>
                  </div>
                  ${
                      kinds.length <= fewKinds
                          ? null
                          : html`<button
                                class="pl-link"
                                type="button"
                                aria-expanded="${all ? 'true' : 'false'}"
                                ${act('plugins.allKinds')}
                            >
                                ${all ? t('plugins.writes.fewer') : t('plugins.writes.all', { n: String(kinds.length) })}
                            </button>`
                  }`;
    return card(
        'writes',
        t('plugins.writes'),
        waiting === 0 ? t('plugins.writes.nothingWaiting') : t('plugins.writes.waitingAll', { n: String(waiting) }),
        n,
        html`${body}
        ${
            kinds.length === 0
                ? null
                : asked === null
                  ? html`<div class="pl-line-row">
                        <p>${t('plugins.rewind.lede')}</p>
                        <button
                            class="btn"
                            type="button"
                            ${busy.value !== null ? html`disabled` : null}
                            ${act('plugins.rewindAsk')}
                        >
                            ${t('plugins.act.rewind')}
                        </button>
                    </div>`
                  : rewindView(id, kinds, asked)
        }`,
    );
}

/**
 * A kind whose run is tried again: in red where this plugin's handler failed it, else held by the plugin whose handler did,
 * by its name where it is known.
 */
function retryingWords(kind: SubscriptionKind, id: string): { words: string; tone: string } {
    const by = failerOfKind(kind, retryFailers.value);
    if (by === id) return { words: t('plugins.writes.retrying'), tone: 'red' };
    return by === null
        ? { words: t('plugins.writes.retrying'), tone: 'amber' }
        : { words: t('plugins.writes.heldBy', { name: nameOfId(by) }), tone: 'amber' };
}

function runsView(runs: SubscriptionRun[] | null, id: string, now: Date): Html {
    if (runs === null) return html`<p class="pl-hint">${t('plugins.runs.reading')}</p>`;
    if (runs.length === 0) return html`<p class="pl-hint">${t('plugins.runs.none')}</p>`;
    return html`<ul class="pl-runlist">
        ${runs.map((each) => html`<li>${when(new Date(each.started_at), now, zone())} · ${runWords(each, id)}</li>`)}
    </ul>`;
}

/**
 * How a run ended for this plugin, in the page's word: failed, with the code, only where its own handler failed; stopped at
 * another plugin where that one failed and the run does not say what this one did; and for one it handled, whether or not
 * another failed, what this plugin's own part of the envelope says it did — written, already written, or skipped and why — never written where
 * it says otherwise; its word as it came where the page has none for it.
 */
function runWords(run: SubscriptionRun, id: string): string {
    const failed = failedAt(run, id);
    if (failed !== null) return `${t('plugins.runs.failed')} · ${failed}`;
    const elsewhere = stoppedElsewhere(run, id);
    if (elsewhere !== null)
        return t(elsewhere.done ? 'plugins.runs.stoppedAfter' : 'plugins.runs.stoppedBefore', {
            name: nameOfId(elsewhere.by),
            code: elsewhere.code,
        });
    if (run.status !== 'succeeded' && run.status !== 'failed') return t(runKey(run.status));
    const own = run.envelope?.[id];
    const said = typeof own === 'object' && own !== null ? (own as { outcome?: unknown; reason?: unknown }) : {};
    if (typeof said.outcome !== 'string' || said.outcome === 'written') return t('plugins.runs.succeeded');
    const word =
        said.outcome === 'already_written'
            ? t('plugins.runs.alreadyWritten')
            : said.outcome === 'skipped'
              ? t('plugins.runs.skipped')
              : said.outcome;
    return typeof said.reason === 'string' && said.reason !== '' ? `${word} · ${said.reason}` : word;
}

const runKey = (status: string): MessageKey =>
    status === 'succeeded'
        ? 'plugins.runs.succeeded'
        : status === 'failed'
          ? 'plugins.runs.failed'
          : status === 'running'
            ? 'plugins.runs.running'
            : 'plugins.runs.superseded';

/**
 * The confirmation of sending earlier facts again: which one kind, chosen by the person (no kind is chosen for them), and
 * since which day; it names the other plugins the chosen kind's chain holds, which get those facts again too.
 */
function rewindView(id: string, kinds: readonly SubscriptionKind[], asked: { kind: string; since: string }): Html {
    const chosen = kinds.find((kind) => kind.kind === asked.kind);
    const others = chosen === undefined ? [] : chosen.chain.filter((each) => each !== id).map(nameOfId);
    const ready = chosen !== undefined && /^\d{4}-\d{2}-\d{2}$/.test(asked.since);
    return html`<div class="pl-confirm" role="group" aria-label="${t('plugins.rewind.title')}">
        <p>${t('plugins.rewind.ask')}</p>
        ${others.length === 0 ? null : html`<p class="pl-hint">${t('plugins.rewind.others', { ids: joined(others) })}</p>`}
        <div class="pl-fields">
            <label for="pl-rewind-kind">${t('plugins.rewind.which')}</label>
            <select id="pl-rewind-kind" class="sel" data-change="plugins.rewindKind">
                <option value="" disabled ${chosen === undefined ? html`selected` : null}>
                    ${t('plugins.rewind.choose')}
                </option>
                ${kinds.map(
                    (kind) =>
                        html`<option value="${kind.kind}" ${asked.kind === kind.kind ? html`selected` : null}>
                            ${kindWords(kind.kind)}
                        </option>`,
                )}
            </select>
            <span id="pl-rewind-since">${t('plugins.rewind.since')}</span>
            <input
                aria-labelledby="pl-rewind-since"
                class="inp"
                type="date"
                value="${asked.since}"
                data-input="plugins.rewindSince"
                data-change="plugins.rewindSince"
            />
        </div>
        <div class="pl-acts">
            <button
                class="btn p"
                type="button"
                ${ready && busy.value === null ? null : html`disabled`}
                ${act('plugins.rewind', id)}
            >
                ${t('plugins.act.sendAgain')}
            </button>
            <button class="btn" type="button" ${act('plugins.rewindCancel')}>${t('plugins.act.cancel')}</button>
        </div>
    </div>`;
}
