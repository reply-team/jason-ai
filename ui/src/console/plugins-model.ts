import type {
    CapabilityGrant,
    ListedPlugin,
    NotificationChannel,
    NotificationsInfo,
    PluginRegistry,
    ReleasedPlugin,
    SubscriptionKind,
    SubscriptionRun,
} from '../api/types';
import { deliveryOf, placesSet, type Delivery } from './plugins-contract';

// The Plugins page's reading of what the runtime says, pure: which state word a plugin takes, what it still needs from the
// person, and what it asks for, entry by entry. Every fact is the runtime's (`plugin.list`, `system.info`,
// `subscription.list`, `subscription.runs`); nothing here is kept or asked.

/** The state words, in the order the first that applies is taken; Off, for a channel turned off, comes before Cannot deliver. */
export const stateOrder = ['needs_setup', 'cannot_deliver', 'unavailable', 'off', 'working'] as const;
export type PluginState = (typeof stateOrder)[number];

/** The capabilities a manifest may ask for, in the order the page lists them. */
export const capabilityOrder = ['http', 'exec', 'api', 'subscriptions', 'env', 'files'] as const;
export type Capability = (typeof capabilityOrder)[number];

/**
 * One thing a plugin asks for, and whether the person has granted it: one entry of one capability; the star of a
 * capability, where the person granted `*`, as a row of its own; or, for the journal kinds it is told about, all of them
 * as one row (`entry` is `*`), which Allow all and Take back all grant and take back.
 */
export interface Asked {
    capability: Capability;
    entry: string;
    granted: boolean;
    /** What grants it: the entry itself, or `*` where a star does; null while nothing does. */
    grantedBy: string | null;
    /**
     * Whether the plugin works without it, so it never makes a plugin wait on the person: an environment variable (another
     * place for a value its settings hold), a folder to write in, a declared host while a host of the person's own stands
     * in for it, and the kinds while some of them are allowed.
     */
    optional: boolean;
    /** Whether the page can grant it with one press: a folder to write in is chosen in the settings file, not here. */
    grantable: boolean;
    /** A host the person granted beyond the ones the manifest names, which it allows (`any_granted_host`). */
    beyond?: boolean;
    /** The hosts of the person's own that stand in for this declared one, while it is not granted itself. */
    instead?: string[];
    /**
     * The field for a host of the person's own, where the manifest says `any_granted_host` (`entry` is empty): granted
     * once any host is, declared or the person's own, and the one need of reaching a host while none is.
     */
    own?: boolean;
    /**
     * On that field, for a plugin that can also write to a file and has no address set: a file in a folder allowed to it
     * stands in for a host, and once it has both, no host is needed.
     */
    orFile?: boolean;
    /** The kinds row: every kind the manifest declares, those allowed, whether by a star, and those allowed one by one. */
    kinds?: { requested: string[]; granted: string[]; star: boolean; own: string[] };
}

/** What still keeps a plugin from working, said in the page's words by the view. */
export type Missing = { what: 'grant'; asked: Asked } | { what: 'channel' } | { what: 'setting'; label: string };

/**
 * Why a plugin cannot deliver: the last delivery failed, the channel's binding is refused, its run is tried again, or
 * the last run of a kind it is told about ended failed at its handler, with that failure's code.
 */
export type Undelivered =
    | { what: 'failed'; reason: string | null; at: string | null }
    | { what: 'binding'; detail: string | null }
    | { what: 'retrying'; kind: string; at: string | null }
    | { what: 'run_failed'; kind: string; reason: string; at: string | null };

export interface Standing {
    state: PluginState;
    missing: Missing[];
    undelivered: Undelivered | null;
    /**
     * A run of a kind it is told about that is tried again for another plugin of the chain, or for one not known: never
     * counted against this one. `by` is the plugin that failed, null where that is not known.
     */
    shared: { kind: string; at: string | null; by: string | null } | null;
    /**
     * A kind whose last run that ended this plugin handled, and `by`, a plugin after it in the chain, then failed for
     * good, in a record that does not say what this one did (`stoppedElsewhere`): never counted against this one, and ended
     * by a later run.
     */
    stopped: { kind: string; by: string } | null;
    /** Whether Jason's notifications are turned off as a whole, which makes a notification plugin Off. */
    notificationsOff: boolean;
    /** The runtime's own words for why it is unavailable, its repair at their end. */
    problems: string[];
    /** The newer version the release publishes; null where it publishes none, or the same. */
    update: string | null;
}

/** What the page knows of one plugin: its own facts, its notification channel, its release and its kinds. */
export interface PluginFacts {
    plugin: ListedPlugin;
    /** Its notification channel as `system.info` says it; null for a plugin that is not named as one, or before a read. */
    channel: NotificationChannel | null;
    /** Whether Jason's notifications are on at all (`Notifications:Enabled`); true before a read. */
    notificationsOn: boolean;
    released: ReleasedPlugin | null;
    /** The subscribed kinds whose chain holds it; empty before a read. */
    kinds: SubscriptionKind[];
    /**
     * For a kind whose run is tried again, the plugin whose handler failed, as that run says it, null where the run names
     * none; a kind whose run was not read is absent.
     */
    failers: Readonly<Record<string, string | null>>;
    /** The declared settings the runtime says are missing, by their labels; empty while it says nothing of settings. */
    settingsMissing: string[];
    /** The channel's newest test, where the page read one: the newer of it and the last real notification decides. */
    tested?: Delivery | null;
    /** The runs of each kind it is told about, newest first, by the kind, where they were read. */
    runs?: Readonly<Record<string, readonly SubscriptionRun[]>>;
}

const sameEntry = (capability: Capability, a: string, b: string): boolean =>
    capability === 'http' ? a.toLowerCase() === b.toLowerCase() : a === b;

/**
 * Whether a file can stand in for the host of a plugin that says `any_granted_host`: `needless` where it can add to a file
 * (`files.append`), a folder is granted to it, a setting names the file and no address is set; `instead` where it could
 * but one of the first two is missing; `no` where an address is set, it writes no file, or the runtime says no settings.
 */
function fileFor(plugin: ListedPlugin): 'needless' | 'instead' | 'no' {
    const { any_granted_host, files } = plugin.capabilities;
    const places = any_granted_host === true && files?.append === true ? placesSet(plugin) : null;
    if (places === null || places.address) return 'no';
    return places.other && files!.granted.length > 0 ? 'needless' : 'instead';
}

function grantOf(
    list: CapabilityGrant | null,
    capability: Capability,
    anyHost = false,
    file: ReturnType<typeof fileFor> = 'no',
): Asked[] {
    if (list === null) return [];
    const star = list.granted.includes('*');
    const declared = (entry: string) => list.requested.some((each) => sameEntry(capability, each, entry));
    const beyond = anyHost ? list.granted.filter((each) => each !== '*' && !declared(each)) : [];
    const rows = list.requested.map((entry): Asked => {
        const own = list.granted.some((each) => sameEntry(capability, each, entry));
        const granted = own || star;
        return {
            capability,
            entry,
            granted,
            grantedBy: own ? entry : star ? '*' : null,
            optional: capability === 'env' || (anyHost && capability === 'http') || (!granted && beyond.length > 0),
            grantable: true,
            ...(granted || beyond.length === 0 ? {} : { instead: beyond }),
        };
    });
    const beyondRows = beyond.map((entry): Asked => ({
        capability,
        entry,
        granted: true,
        grantedBy: entry,
        optional: true,
        grantable: true,
        beyond: true,
    }));
    const starRow: Asked[] =
        star && !list.requested.includes('*')
            ? [{ capability, entry: '*', granted: true, grantedBy: '*', optional: true, grantable: true }]
            : [];
    const ownRow: Asked[] = anyHost
        ? [
              {
                  capability,
                  entry: '',
                  granted: list.granted.length > 0,
                  grantedBy: null,
                  optional: list.granted.length === 0 && file === 'needless',
                  grantable: true,
                  own: true,
                  ...(file === 'no' ? {} : { orFile: true }),
              },
          ]
        : [];
    return [...rows, ...beyondRows, ...starRow, ...ownRow];
}

/** The kinds a plugin is told about, as one row: allowed while every one is, and a need only while none is. */
function kindsOf(list: CapabilityGrant | null): Asked[] {
    if (list === null || list.requested.length === 0) return [];
    const star = list.granted.includes('*');
    const own = list.requested.filter((each) => list.granted.includes(each));
    const granted = star ? list.requested : own;
    return [
        {
            capability: 'subscriptions',
            entry: '*',
            granted: granted.length === list.requested.length,
            grantedBy: star ? '*' : null,
            optional: granted.length > 0,
            grantable: true,
            kinds: { requested: list.requested, granted, star, own },
        },
    ];
}

/** Everything a plugin's manifest asks for, in the page's order, with what is granted of it. */
export function askedOf(plugin: ListedPlugin): Asked[] {
    const caps = plugin.capabilities;
    const exec: CapabilityGrant | null =
        caps.exec === null
            ? null
            : { requested: caps.exec.requested.map((each) => each.name), granted: caps.exec.granted };
    const files: Asked[] =
        caps.files?.append === true
            ? [
                  {
                      capability: 'files',
                      entry: '',
                      granted: caps.files.granted.length > 0,
                      grantedBy: null,
                      optional: true,
                      grantable: false,
                  },
              ]
            : [];
    const by: Record<Capability, Asked[]> = {
        http: grantOf(caps.http, 'http', caps.any_granted_host === true, fileFor(plugin)),
        exec: grantOf(exec, 'exec'),
        api: grantOf(caps.api, 'api'),
        subscriptions: kindsOf(caps.subscriptions),
        env: grantOf(caps.env, 'env'),
        files,
    };
    return capabilityOrder.flatMap((capability) => by[capability]);
}

/**
 * The one act a row of Access offers: Allow, Take back (the entry, the star, or every kind), none where a star covers
 * the entry (the star's own row takes it back), or the settings file for a folder.
 */
export function rowActOf(asked: Asked): 'allow' | 'take_back' | 'by_all' | 'in_settings' {
    if (!asked.grantable) return 'in_settings';
    if (asked.kinds !== undefined) return asked.kinds.granted.length > 0 ? 'take_back' : 'allow';
    if (asked.granted && asked.grantedBy === '*' && asked.entry !== '*') return 'by_all';
    return asked.granted ? 'take_back' : 'allow';
}

/** A newer version the release publishes for this plugin; null where it publishes none or the same. */
export function newerOf(released: ReleasedPlugin | null): string | null {
    return released !== null && released.state === 'behind' ? released.released.version : null;
}

/** The plugin whose handler failed in one run, from that kind's runs: the last handler that ended other than well. */
export function failerOf(runs: readonly SubscriptionRun[], run: string): string | null {
    const found = runs.find((each) => each.id === run);
    if (found === undefined) return null;
    const failed = found.handlers.filter((each) => each.outcome !== undefined && each.outcome !== 'succeeded').at(-1);
    return failed?.plugin_id ?? found.failure?.plugin_id ?? null;
}

/**
 * Who failed a kind's run that is tried again: what the run says where it was read, which may be a plugin removed since,
 * and only where it was not, the one plugin of a chain of one; else unknown.
 */
export function failerOfKind(kind: SubscriptionKind, failers: Readonly<Record<string, string | null>>): string | null {
    const read = failers[kind.kind];
    if (read !== undefined) return read;
    return kind.chain.length === 1 ? kind.chain[0]! : null;
}

/**
 * The one state word a plugin takes, the first that applies, and what stands behind it. A channel turned off, or one while
 * every notification is, delivers nothing: it is Off whatever its last delivery did, and that failure stands behind
 * nothing; a binding it does not take still does, since the channel cannot be turned on until it is mended.
 */
export function standingOf(facts: PluginFacts): Standing {
    const { plugin, channel } = facts;
    const missing: Missing[] = [
        ...facts.settingsMissing.map((label): Missing => ({ what: 'setting', label })),
        ...askedOf(plugin)
            .filter((asked) => !asked.granted && !asked.optional)
            .map((asked): Missing => ({ what: 'grant', asked })),
        ...(plugin.kind === 'notification' && channel === null ? [{ what: 'channel' } as const] : []),
    ];
    const retrying = facts.kinds.filter((kind) => kind.in_flight?.retry_at != null);
    const mine = retrying.find((kind) => failerOfKind(kind, facts.failers) === plugin.id);
    const other = mine === undefined ? retrying[0] : undefined;
    const last = channel === null ? null : deliveryOf(channel, facts.tested ?? null);
    const lastFailed = runFailedOf(facts);
    const notificationsOff = plugin.kind === 'notification' && !facts.notificationsOn;
    const off = notificationsOff || (channel !== null && !channel.on);
    const undelivered: Undelivered | null =
        channel?.readiness === 'binding_invalid'
            ? { what: 'binding', detail: channel.readiness_detail ?? null }
            : last?.outcome === 'failed' && !off
              ? { what: 'failed', reason: last.reason ?? last.code, at: last.at }
              : mine !== undefined
                ? { what: 'retrying', kind: mine.kind, at: mine.in_flight?.retry_at ?? null }
                : lastFailed;
    const shared =
        other === undefined
            ? null
            : { kind: other.kind, at: other.in_flight?.retry_at ?? null, by: failerOfKind(other, facts.failers) };
    const problems = plugin.status === 'unavailable' ? plugin.problems.map((each) => each.message) : [];
    const state: PluginState =
        missing.length > 0
            ? 'needs_setup'
            : undelivered !== null && !off
              ? 'cannot_deliver'
              : plugin.status === 'unavailable'
                ? 'unavailable'
                : off
                  ? 'off'
                  : 'working';
    return {
        state,
        missing,
        undelivered,
        shared,
        stopped: stoppedOf(facts),
        notificationsOff,
        problems,
        update: newerOf(facts.released),
    };
}

/**
 * The first kind it is told about whose last run that decides it, failed at this plugin's handler: a run still running, one
 * this plugin skipped, or one another plugin failed leaves it so, and only a later run it wrote, or had already written,
 * ends it.
 */
function runFailedOf(facts: PluginFacts): Undelivered | null {
    for (const kind of facts.kinds) {
        const decided = facts.runs?.[kind.kind]?.find((each) => decides(each, facts.plugin.id));
        const reason = decided === undefined ? null : failedAt(decided, facts.plugin.id);
        if (decided !== undefined && reason !== null)
            return { what: 'run_failed', kind: kind.kind, reason, at: decided.ended_at };
    }
    return null;
}

/** How a plugin's handler ended the last time it was handed a run's line. */
const lastOf = (run: SubscriptionRun, id: string) => run.handlers.filter((each) => each.plugin_id === id).at(-1);

/**
 * Whether a plugin's handler was done with a run's line: the last time it was handed it, it succeeded, having written or
 * skipped it, which only the envelope tells apart.
 */
const handled = (run: SubscriptionRun, id: string): boolean => lastOf(run, id)?.outcome === 'succeeded';

/**
 * The code a run failed with at this plugin's own handler; null where it did not. A run names the first plugin that
 * failed alone, and each other's failure stands with its handler.
 */
export function failedAt(run: SubscriptionRun, id: string): string | null {
    if (run.status !== 'failed') return null;
    if (run.failure?.plugin_id === id) return run.failure.code;
    const last = lastOf(run, id);
    return last?.outcome === undefined || last.outcome === 'succeeded' ? null : (last.code ?? last.outcome);
}

/**
 * Where a run failed at another plugin of the chain and does not say what this one did, that plugin, its failure's code,
 * and whether this one had handled the line; null for any other run. Such a run is never this plugin's failure. A failure
 * keeps the line from no other plugin and the run keeps what the others said, so this is a run recorded by Jason 0.53 or
 * before, whose chain stopped at the plugin that failed, one cut short when its kind lost its last plugin, or one this
 * plugin was not told of.
 */
export function stoppedElsewhere(run: SubscriptionRun, id: string): { by: string; code: string; done: boolean } | null {
    if (run.failure === null || failedAt(run, id) !== null) return null;
    const done = handled(run, id);
    if (done && run.envelope != null) return null;
    return { by: run.failure.plugin_id, code: run.failure.code, done };
}

/** The first kind it is told about whose last run that ended stopped at another plugin once this one had handled it. */
function stoppedOf(facts: PluginFacts): Standing['stopped'] {
    for (const kind of facts.kinds) {
        const ended = facts.runs?.[kind.kind]?.find((each) => each.status === 'failed' || each.status === 'succeeded');
        const elsewhere = ended === undefined ? null : stoppedElsewhere(ended, facts.plugin.id);
        if (elsewhere?.done === true) return { kind: kind.kind, by: elsewhere.by };
    }
    return null;
}

/**
 * Whether a run decides a plugin's state: one that failed at it; or one it handled, whether or not another plugin failed,
 * where the plugin's own part of the envelope says it wrote, or had already written; a part that says no word is read as
 * written, as the page reads it. A run that failed at another plugin and keeps no envelope decides nothing, since it does
 * not say whether this one wrote the line or skipped it.
 */
function decides(run: SubscriptionRun, id: string): boolean {
    if (failedAt(run, id) !== null) return true;
    if (run.status === 'failed' ? !handled(run, id) || run.envelope == null : run.status !== 'succeeded') return false;
    const own = run.envelope?.[id];
    const outcome = typeof own === 'object' && own !== null ? (own as { outcome?: unknown }).outcome : undefined;
    return typeof outcome !== 'string' || outcome === 'written' || outcome === 'already_written';
}

/**
 * Whether a kind's runs, newest first, as far as they were read, hold for each plugin of its chain a run that decides its
 * state: until they do, an earlier run is read too. No run at all is enough.
 */
export const knownEnough = (runs: readonly SubscriptionRun[], chain: readonly string[]): boolean =>
    runs.length === 0 || chain.every((id) => runs.some((each) => decides(each, id)));

/** Whether a state is one that waits on the person. */
export const needsPerson = (state: PluginState): boolean =>
    state === 'needs_setup' || state === 'cannot_deliver' || state === 'unavailable';

/**
 * Whether a plugin waits on the person: its state is one that does (`needsPerson`), or the release publishes it newer.
 * The sidebar's number and the list's count these, a plugin that is both once.
 */
export const asksToAct = (standing: Pick<Standing, 'state' | 'update'>): boolean =>
    needsPerson(standing.state) || standing.update !== null;

/** The facts of every installed plugin, from what was read; a part not read yet is left out of each. */
export function factsOf(
    registry: PluginRegistry | null,
    notifications: Pick<NotificationsInfo, 'enabled' | 'channels'> | null,
    released: readonly ReleasedPlugin[] | null,
    kinds: readonly SubscriptionKind[],
    failers: Readonly<Record<string, string | null>>,
    settingsMissing: (plugin: ListedPlugin) => string[] = () => [],
    runs: Readonly<Record<string, readonly SubscriptionRun[]>> = {},
): PluginFacts[] {
    if (registry === null) return [];
    return registry.plugins.map((plugin) => ({
        plugin,
        channel: notifications?.channels.find((each) => each.kind === 'plugin' && each.channel === plugin.id) ?? null,
        notificationsOn: notifications?.enabled ?? true,
        released: released?.find((each) => each.id === plugin.id) ?? null,
        kinds: kinds.filter((kind) => kind.chain.includes(plugin.id)),
        failers,
        settingsMissing: settingsMissing(plugin),
        runs,
    }));
}

/** Where the guides of the packages a build carries stand: each package's README, in its folder at `ref`. */
const guidesAt = (ref: string): string => `https://github.com/reply-team/jason-ai/tree/${ref}/plugins/`;

/** A version a release is published under, as its tag names it: a final one or a candidate. */
const releaseVersion = /^\d+\.\d+\.\d+(-rc\.\d+)?$/;

/**
 * The guide a plugin's page links to, and its homepage where that is a different place. For a package the release
 * publishes, it is the README the package carries, in the tree of the release the runtime is (`v<version>`, its tag),
 * and in main only for a build that is no release: one from a checkout, say, whose version is `-dev`. The runtime answers
 * its version with the commit it was built from after a plus, which no tag names, so it is dropped first. For any other
 * package, it is its manifest's homepage.
 */
export function guideOf(
    facts: Pick<PluginFacts, 'plugin' | 'released'>,
    version: string | null = null,
): { guide: string | null; site: string | null } {
    const { homepage, id } = facts.plugin;
    if (facts.released === null) return { guide: homepage, site: null };
    const bare = version?.split('+', 1)[0] ?? '';
    const guide = guidesAt(releaseVersion.test(bare) ? `v${bare}` : 'main') + id;
    // A homepage that is the same README in main is no other place.
    return {
        guide,
        site: homepage === null || homepage === guide || homepage === guidesAt('main') + id ? null : homepage,
    };
}

/**
 * The installed plugins with their standing, by their state word's order (`stateOrder`), then by name: the order inside
 * each of the list's groups, which `listOf` then sorts the rows into (what cannot deliver before what needs setup in the
 * first). A plugin that is not a notification one is not held to a channel it never has.
 */
export function ordered(all: readonly PluginFacts[]): { facts: PluginFacts; standing: Standing }[] {
    return all
        .map((facts) => ({ facts, standing: standingOf(facts) }))
        .sort(
            (a, b) =>
                stateOrder.indexOf(a.standing.state) - stateOrder.indexOf(b.standing.state) ||
                nameOf(a.facts.plugin).localeCompare(nameOf(b.facts.plugin), 'en'),
        );
}

/** A plugin's name as a person reads it: its manifest's name, else its id. */
export const nameOf = (plugin: { id: string; name: string | null }): string => plugin.name ?? plugin.id;

/** The packages the release publishes that are not installed here: the only ones the catalog section offers to install. */
export const notInstalled = (released: readonly ReleasedPlugin[] | null): ReleasedPlugin[] =>
    (released ?? []).filter((each) => each.state === 'not_installed');

/** How many installed plugins wait on the person (`asksToAct`), as the sidebar says it. */
export const waitingOnPerson = (all: readonly PluginFacts[]): number =>
    all.filter((facts) => asksToAct(standingOf(facts))).length;

/** One thing of the list's line, where a plugin waits on the person. */
export type LeftToDo = Missing | { what: 'more'; count: number };

/** What the list's one line says is left to do: at most three things, with the count of the rest. */
export function leftToDo(missing: readonly Missing[]): LeftToDo[] {
    return missing.length > 3 ? [...missing.slice(0, 3), { what: 'more', count: missing.length - 3 }] : [...missing];
}

// ---------------------------------------------------------------------------------------------------------------------
// The one list: every installed plugin, every package the release publishes and this installation has not installed, and
// every catalog entry coming soon, narrowed by the filters ticked and the words typed, in fixed groups.

/** The filters above the list, in their order. */
export const listFilters = [
    'needs_setup',
    'cannot_deliver',
    'update',
    'working',
    'not_installed',
    'coming_soon',
] as const;
export type ListFilter = (typeof listFilters)[number];

/** The filters ticked at every visit: every one but Coming soon. */
export const defaultFilters = (): Set<ListFilter> => new Set(listFilters.filter((each) => each !== 'coming_soon'));

/** The list's groups, in their order: a group with no row is not drawn. */
export const listGroups = ['needs_you', 'update', 'installed', 'not_installed', 'coming_soon'] as const;
export type ListGroup = (typeof listGroups)[number];

/** An entry of the catalog as the desktop read it (`jason plugin search`). */
export interface CatalogEntry {
    id: string;
    name: string;
    state: string;
    kind: string;
    tags: readonly string[];
}

/**
 * One row of the list: its name, the line under it, its kind (`provider`, `notification`, `subscriber`; null where nothing
 * read says it) and the catalog's keywords for it, and, for an installed plugin, its facts and its standing.
 */
export type ListRow = {
    id: string;
    name: string;
    description: string | null;
    kind: string | null;
    tags: readonly string[];
} & ({ at: 'installed'; facts: PluginFacts; standing: Standing } | { at: 'not_installed' } | { at: 'coming_soon' });

/** The filters a row matches: its state's, and Update available beside it for an installed plugin published newer. */
export function filtersOf(row: ListRow): ListFilter[] {
    if (row.at !== 'installed') return [row.at];
    const { state, update } = row.standing;
    const own: ListFilter =
        state === 'needs_setup'
            ? 'needs_setup'
            : state === 'cannot_deliver' || state === 'unavailable'
              ? 'cannot_deliver'
              : 'working';
    return update === null ? [own] : [own, 'update'];
}

/** The group a row is drawn in. */
export function groupOf(row: ListRow): ListGroup {
    if (row.at !== 'installed') return row.at;
    if (needsPerson(row.standing.state)) return 'needs_you';
    return row.standing.update !== null ? 'update' : 'installed';
}

/** Where a row stands in the list: its group, and inside the first one, what cannot deliver before what needs setup. */
const placeOf = (row: ListRow): number =>
    listGroups.indexOf(groupOf(row)) * 2 + (row.at === 'installed' && row.standing.state === 'needs_setup' ? 1 : 0);

/**
 * The whole list, in its order: the installed plugins as `ordered` draws them, then what the release publishes and is not
 * installed, in the release's order, by the catalog's name where it was read and else by the id, then the catalog's
 * entries coming soon, in its order, without any the page already lists. Where the catalog was not read, nothing is
 * coming soon. What is not installed is described by the catalog's description of it, else by the one its manifest gave
 * while it was installed (`manifested`); where neither is known it has none.
 */
export function listOf(
    installed: readonly PluginFacts[],
    released: readonly ReleasedPlugin[] | null,
    catalog: readonly CatalogEntry[] | null,
    descriptions: Readonly<Record<string, string>>,
    manifested: Readonly<Record<string, string>> = {},
): ListRow[] {
    const entry = (id: string) => catalog?.find((each) => each.id === id);
    const rows: ListRow[] = [
        ...ordered(installed).map(({ facts, standing }): ListRow => ({
            at: 'installed',
            id: facts.plugin.id,
            name: nameOf(facts.plugin),
            description: facts.plugin.description,
            kind: facts.plugin.kind,
            tags: entry(facts.plugin.id)?.tags ?? [],
            facts,
            standing,
        })),
        ...notInstalled(released).map((each): ListRow => ({
            at: 'not_installed',
            id: each.id,
            name: entry(each.id)?.name ?? each.id,
            description: descriptions[each.id] ?? manifested[each.id] ?? null,
            kind: entry(each.id)?.kind ?? null,
            tags: entry(each.id)?.tags ?? [],
        })),
    ];
    const held = new Set(rows.map((each) => each.id));
    const soon = (catalog ?? [])
        .filter((each) => each.state === 'coming_soon' && !held.has(each.id))
        .map((each): ListRow => ({
            at: 'coming_soon',
            id: each.id,
            name: each.name,
            description: descriptions[each.id] ?? null,
            kind: each.kind,
            tags: each.tags,
        }));
    return [...rows, ...soon].sort((a, b) => placeOf(a) - placeOf(b));
}

/** How many rows of the whole list each filter matches, a zero included. */
export function countsOf(rows: readonly ListRow[]): Record<ListFilter, number> {
    const counts = Object.fromEntries(listFilters.map((each) => [each, 0])) as Record<ListFilter, number>;
    for (const row of rows) for (const filter of filtersOf(row)) counts[filter]++;
    return counts;
}

/** The words of a search, as typed: cut at every space, case ignored. */
export const searchWords = (text: string): string[] =>
    text
        .toLowerCase()
        .split(/\s+/)
        .filter((each) => each !== '');

/**
 * How a row answers the words: `name` where every word is found and one of them in its name or its id, `text` where every
 * word is found and none in those, null where a word is found nowhere. A word is found anywhere inside the name, the id,
 * the description, the kind's word or one of the catalog's keywords.
 */
function matchOf(row: ListRow, words: readonly string[], kindWord: (kind: string) => string): 'name' | 'text' | null {
    const named = [row.name, row.id].map((each) => each.toLowerCase());
    const told = [row.description ?? '', row.kind === null ? '' : kindWord(row.kind), ...row.tags].map((each) =>
        each.toLowerCase(),
    );
    let byName = words.length === 0;
    for (const word of words) {
        const inName = named.some((each) => each.includes(word));
        if (!inName && !told.some((each) => each.includes(word))) return null;
        byName ||= inName;
    }
    return byName ? 'name' : 'text';
}

/**
 * The rows the list shows: those that at least one ticked filter matches and every word typed is found in, in the list's
 * groups and order, a row matched by its name or id before one matched by the rest alone inside its group.
 */
export function shownOf(
    rows: readonly ListRow[],
    ticked: ReadonlySet<ListFilter>,
    words: readonly string[],
    kindWord: (kind: string) => string,
): ListRow[] {
    return rows
        .filter((row) => filtersOf(row).some((each) => ticked.has(each)))
        .flatMap((row) => {
            const match = matchOf(row, words, kindWord);
            return match === null
                ? []
                : [{ row, rank: listGroups.indexOf(groupOf(row)) * 2 + (match === 'text' ? 1 : 0) }];
        })
        .sort((a, b) => a.rank - b.rank)
        .map((each) => each.row);
}

/** A row's main act. */
export type MainAct = 'fix' | 'set_up' | 'update' | 'open' | 'install';

/**
 * A row's acts: its main one, and whether Update stands beside it as a second, quiet one, which only a row that waits on
 * the person has, where the release publishes it newer. Update is offered only where the desktop can update; a coming-soon
 * row has none.
 */
export function rowActsOf(row: ListRow, canUpdate: boolean): { main: MainAct | null; update: boolean } {
    if (row.at === 'not_installed') return { main: 'install', update: false };
    if (row.at === 'coming_soon') return { main: null, update: false };
    const { state, update } = row.standing;
    const newer = canUpdate && update !== null;
    if (state === 'cannot_deliver' || state === 'unavailable') return { main: 'fix', update: newer };
    if (state === 'needs_setup') return { main: 'set_up', update: newer };
    return { main: newer ? 'update' : 'open', update: false };
}
