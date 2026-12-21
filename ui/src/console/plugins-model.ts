import type {
    CapabilityGrant,
    ListedPlugin,
    NotificationChannel,
    PluginRegistry,
    ReleasedPlugin,
    SubscriptionKind,
} from '../api/types';
import { deliveryOf, type Delivery } from './plugins-contract';

// The Plugins page's reading of what the runtime says, pure: which state word a plugin takes, what it still needs from the
// person, and what it asks for, entry by entry. Every fact is the runtime's (`plugin.list`, `system.info`,
// `subscription.list`); nothing here is kept or asked.

/** The state words, in the order the first that applies is taken. */
export const stateOrder = ['needs_setup', 'cannot_deliver', 'unavailable', 'off', 'working'] as const;
export type PluginState = (typeof stateOrder)[number];

/** The capabilities a manifest may ask for, in the order the page lists them. */
export const capabilityOrder = ['http', 'exec', 'api', 'subscriptions', 'env', 'files'] as const;
export type Capability = (typeof capabilityOrder)[number];

/** One thing a plugin asks for: one entry of one capability, and whether the person has granted it. */
export interface Asked {
    capability: Capability;
    entry: string;
    granted: boolean;
    /** The entry a Take back names: the entry itself, or `*` where a star grants it. */
    grantedBy: string | null;
    /**
     * Whether the plugin works without it. An environment variable is another place for a value its settings hold, so a
     * variable not granted never makes a plugin wait on the person.
     */
    optional: boolean;
    /** Whether the page can grant it with one press: a folder to write in is chosen in the settings file, not here. */
    grantable: boolean;
}

/** What still keeps a plugin from working, said in the page's words by the view. */
export type Missing = { what: 'grant'; asked: Asked } | { what: 'channel' } | { what: 'setting'; label: string };

/** Why a plugin cannot deliver: the last delivery failed, the channel's binding is refused, or a run is tried again. */
export type Undelivered =
    | { what: 'failed'; reason: string | null; at: string | null }
    | { what: 'binding'; detail: string | null }
    | { what: 'retrying'; kind: string; at: string | null };

export interface Standing {
    state: PluginState;
    missing: Missing[];
    undelivered: Undelivered | null;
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
    released: ReleasedPlugin | null;
    /** The subscribed kinds whose chain holds it; empty before a read. */
    kinds: SubscriptionKind[];
    /** The declared settings not set yet, by their labels; empty while the runtime says nothing of settings. */
    settingsMissing: string[];
    /** The channel's newest test, where the page read one: the newer of it and the last real notification decides. */
    tested?: Delivery | null;
}

const sameHost = (a: string, b: string): boolean => a.toLowerCase() === b.toLowerCase();

function grantOf(list: CapabilityGrant | null, capability: Capability): Asked[] {
    if (list === null) return [];
    const star = list.granted.includes('*');
    return list.requested.map((entry) => {
        const own = list.granted.some((each) => (capability === 'http' ? sameHost(each, entry) : each === entry));
        return {
            capability,
            entry,
            granted: own || star,
            grantedBy: own ? entry : star ? '*' : null,
            optional: capability === 'env',
            grantable: true,
        };
    });
}

/** Everything a plugin's manifest asks for, entry by entry, in the page's order, with what is granted of it. */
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
                      optional: false,
                      grantable: false,
                  },
              ]
            : [];
    const by: Record<Capability, Asked[]> = {
        http: grantOf(caps.http, 'http'),
        exec: grantOf(exec, 'exec'),
        api: grantOf(caps.api, 'api'),
        subscriptions: grantOf(caps.subscriptions, 'subscriptions'),
        env: grantOf(caps.env, 'env'),
        files,
    };
    return capabilityOrder.flatMap((capability) => by[capability]);
}

/** A newer version the release publishes for this plugin; null where it publishes none or the same. */
export function newerOf(released: ReleasedPlugin | null): string | null {
    return released !== null && released.state === 'behind' ? released.released.version : null;
}

/** The one state word a plugin takes, the first that applies, and what stands behind it. */
export function standingOf(facts: PluginFacts): Standing {
    const { plugin, channel } = facts;
    const missing: Missing[] = [
        ...facts.settingsMissing.map((label): Missing => ({ what: 'setting', label })),
        ...askedOf(plugin)
            .filter((asked) => !asked.granted && !asked.optional)
            .map((asked): Missing => ({ what: 'grant', asked })),
        ...(plugin.kind === 'notification' && channel === null ? [{ what: 'channel' } as const] : []),
    ];
    const retrying = facts.kinds.find((kind) => kind.in_flight?.retry_at != null);
    const last = channel === null ? null : deliveryOf(channel, facts.tested ?? null);
    const undelivered: Undelivered | null =
        channel?.readiness === 'binding_invalid'
            ? { what: 'binding', detail: channel.readiness_detail ?? null }
            : last?.outcome === 'failed'
              ? { what: 'failed', reason: last.reason ?? last.code, at: last.at }
              : retrying !== undefined
                ? { what: 'retrying', kind: retrying.kind, at: retrying.in_flight?.retry_at ?? null }
                : null;
    const problems = plugin.status === 'unavailable' ? plugin.problems.map((each) => each.message) : [];
    const state: PluginState =
        missing.length > 0
            ? 'needs_setup'
            : undelivered !== null
              ? 'cannot_deliver'
              : plugin.status === 'unavailable'
                ? 'unavailable'
                : channel !== null && !channel.on
                  ? 'off'
                  : 'working';
    return { state, missing, undelivered, problems, update: newerOf(facts.released) };
}

/** Whether a state is one that waits on the person: the sidebar counts these. */
export const needsPerson = (state: PluginState): boolean =>
    state === 'needs_setup' || state === 'cannot_deliver' || state === 'unavailable';

/** The facts of every installed plugin, from what was read; a part not read yet is left out of each. */
export function factsOf(
    registry: PluginRegistry | null,
    channels: readonly NotificationChannel[] | null,
    released: readonly ReleasedPlugin[] | null,
    kinds: readonly SubscriptionKind[],
    settingsMissing: (plugin: ListedPlugin) => string[] = () => [],
): PluginFacts[] {
    if (registry === null) return [];
    return registry.plugins.map((plugin) => ({
        plugin,
        channel: channels?.find((each) => each.kind === 'plugin' && each.channel === plugin.id) ?? null,
        released: released?.find((each) => each.id === plugin.id) ?? null,
        kinds: kinds.filter((kind) => kind.chain.includes(plugin.id)),
        settingsMissing: settingsMissing(plugin),
    }));
}

/**
 * The installed plugins in the order the list draws them: those that wait on the person first, then by their state's
 * order, then by name. A plugin that is not a notification one is not held to a channel it never has.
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

/** The packages the release publishes that are not installed here: what the catalog section offers by default. */
export const notInstalled = (released: readonly ReleasedPlugin[] | null): ReleasedPlugin[] =>
    (released ?? []).filter((each) => each.state === 'not_installed');

/** How many installed plugins wait on the person, as the sidebar says it. */
export const waitingOnPerson = (all: readonly PluginFacts[]): number =>
    all.filter((facts) => needsPerson(standingOf(facts).state)).length;

/** One thing of the list's line, where a plugin waits on the person. */
export type LeftToDo = Missing | { what: 'kinds'; count: number } | { what: 'more'; count: number };

/**
 * What the list's one line says is left to do: the facts a plugin is not yet told as one count where there are more than
 * one (a subscriber may ask for every kind of the journal), and at most three things, with the count of the rest.
 */
export function leftToDo(missing: readonly Missing[]): LeftToDo[] {
    const told = missing.filter((each) => each.what === 'grant' && each.asked.capability === 'subscriptions');
    const things: LeftToDo[] =
        told.length > 1
            ? [...missing.filter((each) => !told.includes(each)), { what: 'kinds', count: told.length }]
            : [...missing];
    return things.length > 3 ? [...things.slice(0, 3), { what: 'more', count: things.length - 3 }] : things;
}
