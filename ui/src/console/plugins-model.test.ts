import { describe, expect, it } from 'vitest';
import type {
    ListedPlugin,
    NotificationChannel,
    ReleasedPlugin,
    SubscriptionKind,
    SubscriptionRun,
} from '../api/types';
import {
    askedOf,
    countsOf,
    defaultFilters,
    factsOf,
    failerOf,
    filtersOf,
    groupOf,
    guideOf,
    knownEnough,
    leftToDo,
    listOf,
    ordered,
    rowActOf,
    rowActsOf,
    searchWords,
    shownOf,
    standingOf,
    failedAt,
    stoppedElsewhere,
    waitingOnPerson,
    type Asked,
    type ListRow,
    type Missing,
    type PluginFacts,
} from './plugins-model';

const plugin = (over: Partial<ListedPlugin> & Pick<ListedPlugin, 'id' | 'kind'>): ListedPlugin => ({
    version: '1.0.0',
    name: null,
    description: null,
    homepage: null,
    digest: 'sha256:x',
    operations: [],
    capabilities: { exec: null, http: null, env: null, api: null, subscriptions: null },
    status: 'valid',
    problems: [],
    ...over,
});

const channel = (over: Partial<NotificationChannel> = {}): NotificationChannel => ({
    channel: 'chat',
    kind: 'plugin',
    on: true,
    outcome: null,
    reason: null,
    code: null,
    class: null,
    at: null,
    readiness: 'ready',
    readiness_detail: null,
    ...over,
});

const facts = (over: Partial<PluginFacts> & Pick<PluginFacts, 'plugin'>): PluginFacts => ({
    channel: null,
    notificationsOn: true,
    released: null,
    kinds: [],
    failers: {},
    settingsMissing: [],
    ...over,
});

const kind = (over: Partial<SubscriptionKind> & Pick<SubscriptionKind, 'kind' | 'chain'>): SubscriptionKind => ({
    cursor: null,
    head: null,
    lag: 0,
    waiting_on: [],
    in_flight: null,
    rest_until: null,
    ...over,
});

const chat = plugin({
    id: 'chat',
    kind: 'notification',
    capabilities: {
        exec: null,
        http: { requested: ['chat.example.org'], granted: [] },
        env: { requested: ['CHAT_TOKEN'], granted: [] },
        api: null,
        subscriptions: null,
    },
});
const allowed = plugin({
    ...chat,
    capabilities: { ...chat.capabilities, http: { requested: ['chat.example.org'], granted: ['Chat.Example.org'] } },
});

/** ntfy as the desktop's old card set it up for a server of the person's own: that host granted, ntfy.sh not. */
const ntfyOwnServer = plugin({
    id: 'ntfy',
    kind: 'notification',
    capabilities: {
        exec: null,
        http: { requested: ['ntfy.sh'], granted: ['ntfy.example.com'] },
        any_granted_host: true,
        env: { requested: ['NTFY_TOKEN'], granted: [] },
        api: null,
        subscriptions: null,
    },
});

/** Every kind journal-forwarder's manifest declares stands for many; a handful is enough to hold the rule. */
const forwardedKinds = ['approval_superseded', 'campaign_created', 'message_sent_observed', 'reply_classified'];

/** journal-forwarder forwarding by URL alone, to a receiver of the person's own, told every kind by a star. */
const forwarderByUrl = plugin({
    id: 'journal-forwarder',
    kind: 'subscriber',
    capabilities: {
        exec: null,
        http: { requested: ['localhost:8787'], granted: ['hooks.example.com'] },
        any_granted_host: true,
        env: {
            requested: ['JOURNAL_FORWARDER_URL', 'JOURNAL_FORWARDER_TOKEN', 'JOURNAL_FORWARDER_FILE'],
            granted: [],
        },
        api: null,
        subscriptions: { requested: forwardedKinds, granted: ['*'] },
        files: { append: true, granted: [] },
    },
});

describe('the state word', () => {
    it('is Needs setup while a host it asks for is not allowed, and never for a variable not granted', () => {
        const standing = standingOf(facts({ plugin: chat, channel: channel() }));
        expect(standing.state).toBe('needs_setup');
        expect(standing.missing).toEqual([
            { what: 'grant', asked: expect.objectContaining({ capability: 'http', entry: 'chat.example.org' }) },
        ]);
        expect(standingOf(facts({ plugin: allowed, channel: channel() })).state).toBe('working');
    });

    it('is Needs setup for a notification plugin no channel names, and for a declared setting not set', () => {
        expect(standingOf(facts({ plugin: allowed })).missing).toEqual([{ what: 'channel' }]);
        expect(standingOf(facts({ plugin: allowed, channel: channel(), settingsMissing: ['Token'] })).missing).toEqual([
            { what: 'setting', label: 'Token' },
        ]);
    });

    it('takes the first that applies: Cannot deliver over Unavailable over Off over Working, a channel turned off never the first', () => {
        const failed = channel({ on: false, outcome: 'failed', reason: 'refused', at: '2026-10-16T09:00:00.000Z' });
        const unavailable = {
            ...allowed,
            status: 'unavailable',
            problems: [{ code: 'x', path: null, message: 'Fix it.' }],
        };
        expect(standingOf(facts({ plugin: unavailable, channel: { ...failed, on: true } })).state).toBe(
            'cannot_deliver',
        );
        expect(standingOf(facts({ plugin: unavailable, channel: failed })).state).toBe('unavailable');
        expect(standingOf(facts({ plugin: unavailable, channel: channel({ on: false }) }))).toMatchObject({
            state: 'unavailable',
            problems: ['Fix it.'],
        });
        expect(standingOf(facts({ plugin: allowed, channel: channel({ on: false }) })).state).toBe('off');
        expect(
            standingOf(facts({ plugin: allowed, channel: channel({ readiness: 'binding_invalid' }) })).undelivered,
        ).toEqual({
            what: 'binding',
            detail: null,
        });
    });

    it('is Off for a channel turned off, whatever its last delivery or its last test did', () => {
        const at = '2026-10-16T09:00:00.000Z';
        const failed = channel({ on: false, outcome: 'failed', reason: 'refused', at });
        const off = standingOf(facts({ plugin: allowed, channel: failed }));
        expect([off.state, off.undelivered]).toEqual(['off', null]);
        const test = { outcome: 'failed', code: 'unauthorized', reason: null, at, test: true };
        expect(standingOf(facts({ plugin: allowed, channel: channel({ on: false }), tested: test })).state).toBe('off');
        const silent = facts({ plugin: allowed, channel: { ...failed, on: true }, notificationsOn: false });
        expect(standingOf(silent).state).toBe('off');
        // A binding it does not take is still said on its page, since the channel cannot be turned on until it is mended.
        const refused = standingOf(
            facts({ plugin: allowed, channel: channel({ on: false, readiness: 'binding_invalid' }) }),
        );
        expect([refused.state, refused.undelivered?.what]).toEqual(['off', 'binding']);
        // Turned on again, the failure is said again.
        expect(standingOf(facts({ plugin: allowed, channel: { ...failed, on: true } })).state).toBe('cannot_deliver');
    });

    it('is Cannot deliver after a failed test newer than the last real delivery, and Working once a later one arrives', () => {
        const test = { outcome: 'failed', code: 'unauthorized', reason: null, at: '2026-10-02T00:00:00Z', test: true };
        const delivered = channel({ outcome: 'delivered', at: '2026-10-01T00:00:00Z' });
        const standing = standingOf(facts({ plugin: allowed, channel: delivered, tested: test }));
        expect(standing.state).toBe('cannot_deliver');
        expect(standing.undelivered).toEqual({ what: 'failed', reason: 'unauthorized', at: '2026-10-02T00:00:00Z' });
        const later = channel({ outcome: 'delivered', at: '2026-10-03T00:00:00Z' });
        expect(standingOf(facts({ plugin: allowed, channel: later, tested: test })).state).toBe('working');
    });

    it('is Off for a notification plugin while Jason’s notifications are turned off, whatever its own switch says', () => {
        const standing = standingOf(facts({ plugin: allowed, channel: channel(), notificationsOn: false }));
        expect(standing.state).toBe('off');
        expect(standing.notificationsOff).toBe(true);
        expect(standingOf(facts({ plugin: allowed, channel: channel() })).notificationsOff).toBe(false);
    });

    it('says a newer version only where the release publishes one', () => {
        const behind: ReleasedPlugin = {
            id: 'chat',
            state: 'behind',
            released: { version: '1.0.3', digest: 'a' },
            installed: { version: '1.0.2', digest: 'b' },
        };
        expect(standingOf(facts({ plugin: allowed, channel: channel(), released: behind })).update).toBe('1.0.3');
        expect(standingOf(facts({ plugin: allowed, released: { ...behind, state: 'differs' } })).update).toBeNull();
    });
});

describe('a host of the person’s own, where the manifest says any_granted_host', () => {
    it('reads ntfy pointed at its own server as set up, and lists that host as allowed', () => {
        const standing = standingOf(facts({ plugin: ntfyOwnServer, channel: channel({ channel: 'ntfy' }) }));
        expect(standing.state).toBe('working');
        expect(standing.missing).toEqual([]);
        const http = askedOf(ntfyOwnServer).filter((each) => each.capability === 'http');
        expect(
            http.map((each) => [each.entry, each.granted, each.optional, each.grantedBy, each.beyond ?? false]),
        ).toEqual([
            ['ntfy.sh', false, true, null, false],
            ['ntfy.example.com', true, true, 'ntfy.example.com', true],
            ['', true, false, null, false],
        ]);
        expect(http[0]!.instead).toEqual(['ntfy.example.com']);
        expect(rowActOf(http[1]!)).toBe('take_back');
    });

    it('reads journal-forwarder forwarding by URL alone as set up: no folder and no variable is a need', () => {
        const standing = standingOf(
            facts({
                plugin: forwarderByUrl,
                kinds: [kind({ kind: 'campaign_created', chain: ['journal-forwarder'] })],
            }),
        );
        expect(standing.state).toBe('working');
        expect(standing.missing).toEqual([]);
        const files = askedOf(forwarderByUrl).find((each) => each.capability === 'files')!;
        expect([files.granted, files.optional, rowActOf(files)]).toEqual([false, true, 'in_settings']);
    });

    it('holds a host beyond the manifest to nothing where the manifest does not say the word', () => {
        const strict = plugin({
            ...ntfyOwnServer,
            capabilities: { ...ntfyOwnServer.capabilities, any_granted_host: false },
        });
        expect(standingOf(facts({ plugin: strict, channel: channel({ channel: 'ntfy' }) })).state).toBe('needs_setup');
        expect(askedOf(strict).filter((each) => each.capability === 'http')).toHaveLength(1);
    });
});

describe('what a plugin asks for', () => {
    it('says the kinds it is told about as one row, granted by a star, and the star is what Take back all takes', () => {
        const told = askedOf(forwarderByUrl).filter((each) => each.capability === 'subscriptions');
        expect(told).toHaveLength(1);
        expect(told[0]).toMatchObject({
            entry: '*',
            granted: true,
            grantedBy: '*',
            kinds: { requested: forwardedKinds, granted: forwardedKinds, star: true, own: [] },
        });
        expect(rowActOf(told[0]!)).toBe('take_back');
    });

    it('needs the kinds only while none is allowed: a person who narrowed them has set it up', () => {
        const crm = (granted: string[]) =>
            plugin({
                id: 'crm',
                kind: 'subscriber',
                capabilities: {
                    exec: null,
                    http: null,
                    env: null,
                    api: null,
                    subscriptions: { requested: ['a', 'b', 'c'], granted },
                },
            });
        expect(standingOf(facts({ plugin: crm([]) })).missing).toEqual([
            { what: 'grant', asked: expect.objectContaining({ capability: 'subscriptions', entry: '*' }) },
        ]);
        const some = askedOf(crm(['b']))[0]!;
        expect([some.granted, some.optional, some.kinds?.own]).toEqual([false, true, ['b']]);
        expect(standingOf(facts({ plugin: crm(['b']) })).state).toBe('working');
    });

    it('lists a star of another capability as a row of its own; a row it covers is allowed by it and has no Take back', () => {
        const starred = plugin({
            id: 'crm',
            kind: 'provider',
            capabilities: {
                exec: null,
                http: { requested: ['a.example', 'b.example'], granted: ['*'] },
                env: null,
                api: { requested: ['read'], granted: [] },
                subscriptions: null,
            },
        });
        const rows = askedOf(starred);
        expect(rows.map((each) => [each.capability, each.entry, each.grantedBy, rowActOf(each)])).toEqual([
            ['http', 'a.example', '*', 'by_all'],
            ['http', 'b.example', '*', 'by_all'],
            ['http', '*', '*', 'take_back'],
            ['api', 'read', null, 'allow'],
        ]);
    });
});

describe('a run tried again', () => {
    const shared = (failers: Record<string, string> = {}) => {
        const crm = plugin({ id: 'crm', kind: 'subscriber' });
        const sent = kind({
            kind: 'message_sent_observed',
            chain: ['crm', 'journal-forwarder'],
            lag: 1,
            in_flight: { run: 'sbr_1', line: 'jrn_2', started_at: 'a', retry_at: 'b' },
        });
        return (id: string) =>
            standingOf(facts({ plugin: id === 'crm' ? crm : forwarderByUrl, kinds: [sent], failers }));
    };

    it('is Cannot deliver for the plugin whose handler failed, and only for it', () => {
        const of = shared({ message_sent_observed: 'journal-forwarder' });
        expect(of('journal-forwarder').undelivered).toEqual({
            what: 'retrying',
            kind: 'message_sent_observed',
            at: 'b',
        });
        expect(of('journal-forwarder').state).toBe('cannot_deliver');
        expect(of('crm').state).toBe('working');
        expect(of('crm').shared).toEqual({ kind: 'message_sent_observed', at: 'b', by: 'journal-forwarder' });
    });

    it('blames nobody while it is not known which failed, and says a plugin told the same facts did', () => {
        const of = shared();
        expect(of('crm').state).toBe('working');
        expect(of('journal-forwarder').state).toBe('working');
        expect(of('crm').shared).toEqual({ kind: 'message_sent_observed', at: 'b', by: null });
    });

    it('blames the one plugin a chain holds without asking', () => {
        const alone = kind({
            kind: 'message_sent_observed',
            chain: ['crm'],
            in_flight: { run: 'sbr_1', line: 'jrn_2', started_at: 'a', retry_at: 'b' },
        });
        const crm = plugin({ id: 'crm', kind: 'subscriber' });
        expect(standingOf(facts({ plugin: crm, kinds: [alone] })).state).toBe('cannot_deliver');
        // Its runs, once read, say who failed: a plugin removed since, or nobody it names.
        const read = (by: string | null) =>
            standingOf(facts({ plugin: crm, kinds: [alone], failers: { message_sent_observed: by } }));
        expect(read('journal-forwarder')).toMatchObject({
            state: 'working',
            undelivered: null,
            shared: { by: 'journal-forwarder' },
        });
        expect(read(null)).toMatchObject({ state: 'working', shared: { by: null } });
    });

    it('finds the failing plugin in the run’s handlers', () => {
        const run = (over: Partial<SubscriptionRun>): SubscriptionRun => ({
            id: 'sbr_1',
            kind: 'message_sent_observed',
            line: 'jrn_2',
            status: 'running',
            started_at: 'a',
            ended_at: null,
            handlers: [
                { plugin_id: 'crm', started_at: 'a', outcome: 'succeeded', duration_ms: 3 },
                { plugin_id: 'journal-forwarder', started_at: 'a', outcome: 'transient', code: 'x', duration_ms: 3 },
            ],
            failure: null,
            ...over,
        });
        expect(failerOf([run({ id: 'sbr_0' }), run({})], 'sbr_1')).toBe('journal-forwarder');
        expect(failerOf([run({ handlers: [] })], 'sbr_1')).toBeNull();
        expect(failerOf([], 'sbr_1')).toBeNull();
    });
});

describe('the list and the count', () => {
    it('puts what waits on the person first, and counts it', () => {
        const all = factsOf(
            {
                snapshot: { id: 's', loaded_at: 'a', source: 'startup', plugin_count: 2 },
                plugins: [allowed, chat],
                last_reload: null,
                activated: true,
            },
            { enabled: true, channels: [channel()] },
            null,
            [],
            {},
        );
        expect(ordered(all).map((each) => each.standing.state)).toEqual(['needs_setup', 'working']);
        expect(waitingOnPerson(all)).toBe(1);
        expect(factsOf(null, null, null, [], {})).toEqual([]);
    });

    it('counts each plugin not set up, and a plugin the release publishes newer, a plugin that is both once', () => {
        const behind: ReleasedPlugin = {
            id: 'chat',
            state: 'behind',
            released: { version: '1.0.3', digest: 'a' },
            installed: { version: '1.0.2', digest: 'b' },
        };
        const nine = Array.from({ length: 9 }, (_, n) => facts({ plugin: { ...chat, id: `chat-${n}` } }));
        expect(nine.map((each) => standingOf(each).state)).toEqual(Array(9).fill('needs_setup'));
        expect(waitingOnPerson(nine)).toBe(9);
        const working = facts({ plugin: allowed, channel: channel(), released: behind });
        expect(standingOf(working).state).toBe('working');
        expect(waitingOnPerson([working])).toBe(1);
        const both = facts({ plugin: chat, released: behind });
        expect(standingOf(both)).toMatchObject({ state: 'needs_setup', update: '1.0.3' });
        expect(waitingOnPerson([both])).toBe(1);
        expect(waitingOnPerson([...nine, working, both])).toBe(11);
    });
});

describe('what is left to do, said in one line', () => {
    const grant = (capability: Asked['capability'], entry: string): Missing => ({
        what: 'grant',
        asked: { capability, entry, granted: false, grantedBy: null, optional: false, grantable: true },
    });

    it('says at most three things with the count of the rest', () => {
        expect(leftToDo([grant('subscriptions', '*')])).toEqual([grant('subscriptions', '*')]);
        const many = ['a.example', 'b.example', 'c.example', 'd.example', 'e.example'].map((host) =>
            grant('http', host),
        );
        expect(leftToDo(many)).toEqual([...many.slice(0, 3), { what: 'more', count: 2 }]);
    });
});

describe('a subscriber whose last run of a kind failed', () => {
    const hubspot = plugin({ id: 'hubspot', kind: 'subscriber' });
    const told = kind({ kind: 'suppression_added', chain: ['hubspot'] });
    const run = (over: Partial<SubscriptionRun> & Pick<SubscriptionRun, 'id' | 'status'>): SubscriptionRun => ({
        kind: 'suppression_added',
        line: 'jrn_1',
        started_at: '2026-10-16T09:00:00.000Z',
        ended_at: '2026-10-16T09:00:01.000Z',
        handlers: [],
        failure: null,
        ...over,
    });
    const written = run({ id: 'sbr_2', status: 'succeeded' });
    const refused = run({
        id: 'sbr_1',
        status: 'failed',
        ended_at: '2026-10-16T09:00:02.000Z',
        failure: { plugin_id: 'hubspot', class: 'permanent', code: 'hubspot_unauthorized' },
    });
    const of = (runs: SubscriptionRun[], over: Partial<SubscriptionKind> = {}) =>
        standingOf(facts({ plugin: hubspot, kinds: [{ ...told, ...over }], runs: { suppression_added: runs } }));

    it('works while its last run succeeded', () => {
        expect([of([written]).state, of([written]).undelivered]).toEqual(['working', null]);
    });

    it('cannot deliver once its last run failed permanently, with the failure’s code as the reason', () => {
        expect(of([refused, written]).state).toBe('cannot_deliver');
        expect(of([refused, written]).undelivered).toEqual({
            what: 'run_failed',
            kind: 'suppression_added',
            reason: 'hubspot_unauthorized',
            at: '2026-10-16T09:00:02.000Z',
        });
    });

    it('works again once a later run of that kind succeeded, and stays undelivered while a later one only runs', () => {
        expect(of([run({ id: 'sbr_3', status: 'succeeded' }), refused, written]).state).toBe('working');
        expect(of([run({ id: 'sbr_3', status: 'running', ended_at: null }), refused]).state).toBe('cannot_deliver');
    });

    it('says the run tried again while it waits on its retry, failed before or not', () => {
        const retried = of([run({ id: 'sbr_3', status: 'running', ended_at: null }), refused], {
            in_flight: { run: 'sbr_3', line: 'jrn_3', started_at: 'a', retry_at: 'b' },
        });
        expect([retried.state, retried.undelivered]).toEqual([
            'cannot_deliver',
            { what: 'retrying', kind: 'suppression_added', at: 'b' },
        ]);
    });

    it('stays undelivered after a later run it skipped, and works again once a later one wrote or had already written', () => {
        const said = (id: string, outcome: string) =>
            run({ id, status: 'succeeded', envelope: { hubspot: { outcome, reason: 'channel_not_email' } } });
        expect(of([said('sbr_3', 'skipped'), refused]).state).toBe('cannot_deliver');
        expect(of([said('sbr_4', 'skipped'), said('sbr_3', 'skipped'), refused]).undelivered).toEqual({
            what: 'run_failed',
            kind: 'suppression_added',
            reason: 'hubspot_unauthorized',
            at: '2026-10-16T09:00:02.000Z',
        });
        expect(of([said('sbr_3', 'written'), refused]).state).toBe('working');
        expect(of([said('sbr_3', 'already_written'), refused]).state).toBe('working');
        expect(of([said('sbr_4', 'skipped'), said('sbr_3', 'written'), refused]).state).toBe('working');
    });

    it('knows enough of a kind once each plugin of its chain has a run that decides its state', () => {
        const skipped = run({ id: 'sbr_3', status: 'succeeded', envelope: { hubspot: { outcome: 'skipped' } } });
        const running = run({ id: 'sbr_4', status: 'running', ended_at: null });
        expect(knownEnough([], ['hubspot'])).toBe(true);
        expect(knownEnough([written], ['hubspot'])).toBe(true);
        expect(knownEnough([refused], ['hubspot'])).toBe(true);
        expect(knownEnough([skipped], ['hubspot'])).toBe(false);
        expect(knownEnough([running], ['hubspot'])).toBe(false);
        expect(knownEnough([running, skipped, refused], ['hubspot'])).toBe(true);
        // A run another plugin skipped decides nothing for it, and one this plugin wrote decides it alone.
        const mixed = run({
            id: 'sbr_5',
            status: 'succeeded',
            envelope: { hubspot: { outcome: 'written' }, pipedrive: { outcome: 'skipped' } },
        });
        expect(knownEnough([mixed], ['hubspot', 'pipedrive'])).toBe(false);
        expect(knownEnough([mixed, written], ['hubspot', 'pipedrive'])).toBe(true);
    });

    it('is not blamed for a run another plugin of the chain failed', () => {
        const other = run({
            id: 'sbr_1',
            status: 'failed',
            failure: { plugin_id: 'journal-forwarder', class: 'permanent', code: 'forwarder_refused' },
        });
        expect(of([other]).state).toBe('working');
    });

    // The chain told both, the forwarder first or HubSpot first, recorded by a Jason whose chain stopped at the failure and
    // kept no envelope: a run the other one failed never ends HubSpot's own failure, since nothing says whether HubSpot
    // wrote or only skipped the line.
    const byForwarder = (id: string, handlers: SubscriptionRun['handlers']) =>
        run({
            id,
            status: 'failed',
            handlers,
            failure: { plugin_id: 'journal-forwarder', class: 'permanent', code: 'forwarder_refused' },
        });
    const ended = (plugin_id: string, outcome: string) => ({ plugin_id, started_at: 'a', outcome, duration_ms: 3 });
    const reached = byForwarder('sbr_3', [ended('hubspot', 'succeeded'), ended('journal-forwarder', 'permanent')]);
    const notReached = byForwarder('sbr_3', [ended('journal-forwarder', 'permanent')]);

    it('keeps its own failure through a later run that another plugin failed, reached or not, until one succeeded', () => {
        expect(of([notReached, refused]).undelivered).toMatchObject({
            what: 'run_failed',
            reason: 'hubspot_unauthorized',
        });
        expect(of([reached, refused]).undelivered).toMatchObject({
            what: 'run_failed',
            reason: 'hubspot_unauthorized',
        });
        expect(of([run({ id: 'sbr_4', status: 'succeeded' }), reached, refused]).state).toBe('working');
        expect(of([reached, written]).state).toBe('working');
        expect(knownEnough([notReached], ['hubspot'])).toBe(false);
        expect(knownEnough([reached], ['hubspot', 'journal-forwarder'])).toBe(false);
        expect(knownEnough([reached, written], ['hubspot', 'journal-forwarder'])).toBe(true);
    });

    it('says whose failure stopped a run, and whether this plugin had done its part of it', () => {
        const by = { by: 'journal-forwarder', code: 'forwarder_refused' };
        expect(stoppedElsewhere(reached, 'hubspot')).toEqual({ ...by, done: true });
        expect(stoppedElsewhere(notReached, 'hubspot')).toEqual({ ...by, done: false });
        expect(stoppedElsewhere(reached, 'journal-forwarder')).toBeNull();
        expect(stoppedElsewhere(refused, 'hubspot')).toBeNull();
        expect(stoppedElsewhere(written, 'hubspot')).toBeNull();
    });

    it('says a line it handled was then stopped at another plugin, and still works, until a later run succeeded', () => {
        const stopped = { kind: 'suppression_added', by: 'journal-forwarder' };
        expect(of([reached, written])).toMatchObject({ state: 'working', undelivered: null, stopped });
        expect(of([run({ id: 'sbr_4', status: 'running', ended_at: null }), reached, written]).stopped).toEqual(
            stopped,
        );
        expect(of([run({ id: 'sbr_4', status: 'superseded' }), reached, written]).stopped).toEqual(stopped);
        expect(of([run({ id: 'sbr_4', status: 'succeeded' }), reached]).stopped).toBeNull();
        const skipped = run({ id: 'sbr_4', status: 'succeeded', envelope: { hubspot: { outcome: 'skipped' } } });
        expect(of([skipped, reached, written]).stopped).toBeNull();
        // Before it came here, the line was no part of its work; and its own failure is said as its own.
        expect(of([notReached, written]).stopped).toBeNull();
        expect(of([refused, reached]).stopped).toBeNull();
        expect(of([]).stopped).toBeNull();
    });
});

describe('a run in which one plugin failed and the others were still told', () => {
    const hubspot = plugin({ id: 'hubspot', kind: 'subscriber' });
    const told = kind({ kind: 'suppression_added', chain: ['forwarder', 'hubspot', 'pipedrive'] });
    const run = (hubspotEnded: [string, string?], envelope: Readonly<Record<string, unknown>>): SubscriptionRun => ({
        id: 'sbr_1',
        kind: 'suppression_added',
        line: 'jrn_1',
        status: 'failed',
        started_at: '2026-10-16T09:00:00.000Z',
        ended_at: '2026-10-16T09:00:01.000Z',
        handlers: [
            { plugin_id: 'forwarder', started_at: 'a', outcome: 'permanent', code: 'forwarder_refused' },
            { plugin_id: 'hubspot', started_at: 'a', outcome: hubspotEnded[0], code: hubspotEnded[1] ?? null },
            { plugin_id: 'pipedrive', started_at: 'a', outcome: 'succeeded' },
        ],
        failure: { plugin_id: 'forwarder', class: 'permanent', code: 'forwarder_refused' },
        envelope,
    });
    const wrote = run(['succeeded'], { hubspot: { outcome: 'written' }, pipedrive: { outcome: 'written' } });
    const skipped = run(['succeeded'], { hubspot: { outcome: 'skipped' }, pipedrive: { outcome: 'written' } });
    const failedToo = run(['permanent', 'hubspot_unauthorized'], { pipedrive: { outcome: 'written' } });
    const of = (runs: SubscriptionRun[]) =>
        standingOf(facts({ plugin: hubspot, kinds: [told], runs: { suppression_added: runs } }));

    it('is this plugin’s own failure where its handler failed too, though the run names the first alone', () => {
        expect(failedAt(failedToo, 'hubspot')).toBe('hubspot_unauthorized');
        expect(failedAt(failedToo, 'forwarder')).toBe('forwarder_refused');
        expect(failedAt(failedToo, 'pipedrive')).toBeNull();
        expect(stoppedElsewhere(failedToo, 'hubspot')).toBeNull();
        expect(of([failedToo])).toMatchObject({
            state: 'cannot_deliver',
            undelivered: { what: 'run_failed', kind: 'suppression_added', reason: 'hubspot_unauthorized' },
        });
    });

    it('is work done where this plugin wrote the line, and ends an earlier failure of its own', () => {
        expect(stoppedElsewhere(wrote, 'hubspot')).toBeNull();
        expect(of([wrote, failedToo])).toMatchObject({ state: 'working', undelivered: null, stopped: null });
        expect(knownEnough([wrote], told.chain)).toBe(true);
    });

    it('decides nothing where this plugin skipped the line', () => {
        expect(of([skipped, failedToo]).state).toBe('cannot_deliver');
        expect(knownEnough([skipped], told.chain)).toBe(false);
    });
});

describe('a host of the person’s own, as Access counts it', () => {
    const example = 'default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com';
    const teams = (granted: string[]) =>
        plugin({
            id: 'teams',
            kind: 'notification',
            capabilities: {
                exec: null,
                http: { requested: [example], granted },
                any_granted_host: true,
                env: { requested: ['TEAMS_WEBHOOK_URL'], granted: [] },
                api: null,
                subscriptions: null,
            },
        });
    const http = (granted: string[]) =>
        askedOf(teams(granted))
            .filter((each) => each.capability === 'http')
            .map((each) => [each.entry, each.granted, each.optional, each.own ?? false]);
    const state = (granted: string[]) =>
        standingOf(facts({ plugin: teams(granted), channel: channel({ channel: 'teams' }) }));

    it('with no host granted, needs a host, and the need is the field for one of the person’s own', () => {
        expect(state([]).state).toBe('needs_setup');
        expect(state([]).missing).toEqual([
            {
                what: 'grant',
                asked: {
                    capability: 'http',
                    entry: '',
                    granted: false,
                    grantedBy: null,
                    optional: false,
                    grantable: true,
                    own: true,
                },
            },
        ]);
        expect(http([])).toEqual([
            [example, false, true, false],
            ['', false, false, true],
        ]);
    });

    it('with the declared example alone granted, is complete', () => {
        expect(state([example]).state).toBe('working');
        expect(http([example])).toEqual([
            [example, true, true, false],
            ['', true, false, true],
        ]);
    });

    it('with a host of the person’s own granted, is complete, and the declared host is optional', () => {
        expect(state(['prod-12.westus.logic.azure.com']).state).toBe('working');
        expect(http(['prod-12.westus.logic.azure.com'])).toEqual([
            [example, false, true, false],
            ['prod-12.westus.logic.azure.com', true, true, false],
            ['', true, false, true],
        ]);
    });
});

describe('a host for a plugin that can write to a file instead', () => {
    // The manifest of the shipped journal forwarder: an address, a token and a file, none of them required.
    const entry = (key: string, secret = false) => ({
        key,
        label: key,
        secret,
        required: false,
        help: null,
        variable: null,
        destination_key: null,
    });
    const declared = [entry('url'), entry('token', true), entry('file')];
    const forwarder = (over: { set?: string[]; hosts?: string[]; folders?: string[]; append?: boolean }) =>
        plugin({
            ...forwarderByUrl,
            capabilities: {
                ...forwarderByUrl.capabilities,
                http: { requested: ['localhost:8787'], granted: over.hosts ?? [] },
                files: { append: over.append ?? true, granted: over.folders ?? [] },
            },
            config: { declared, set: over.set ?? [], variables: [], missing: [] },
        });
    const own = (over: Parameters<typeof forwarder>[0]) => askedOf(forwarder(over)).find((each) => each.own)!;
    const state = (over: Parameters<typeof forwarder>[0]) => standingOf(facts({ plugin: forwarder(over) })).state;

    it('is optional once it has a file and a folder to write it in, and no address', () => {
        const file = { set: ['file'], folders: ['/srv/lines'] };
        expect(own(file)).toMatchObject({ optional: true, granted: false, orFile: true });
        expect(state(file)).toBe('working');
        expect(state({ ...file, set: ['file', 'token'] })).toBe('working');
    });

    it('is a need once an address is set, beside a file or alone, until a host is allowed', () => {
        const both = { set: ['url', 'file'], folders: ['/srv/lines'] };
        expect(own(both)).toMatchObject({ optional: false, granted: false });
        expect(own(both).orFile).toBeUndefined();
        expect(state(both)).toBe('needs_setup');
        expect(state({ ...both, hosts: ['hooks.example.com'] })).toBe('working');
        expect(state({ set: ['url'] })).toBe('needs_setup');
    });

    it('counts an address or a file its granted variable gives as set', () => {
        const byVariable = (name: string, set: string[]) => {
            const given = forwarder({ set, folders: ['/srv/lines'] });
            const config = given.config!;
            return standingOf(
                facts({
                    plugin: {
                        ...given,
                        config: {
                            ...config,
                            declared: declared.map((each) =>
                                each.key === name ? { ...each, variable: 'GIVEN' } : each,
                            ),
                            variables: ['GIVEN'],
                        },
                    },
                }),
            ).state;
        };
        expect(byVariable('url', ['file'])).toBe('needs_setup');
        expect(byVariable('file', [])).toBe('working');
    });

    it('is a need while it could write nothing either: no file named, or no folder allowed', () => {
        for (const over of [
            {},
            { set: ['file'] },
            { folders: ['/srv/lines'] },
            { set: ['token'], folders: ['/srv'] },
        ]) {
            expect(state(over)).toBe('needs_setup');
            expect(own(over)).toMatchObject({ optional: false, orFile: true });
        }
    });

    it('is a need for a plugin that writes no file, and where the runtime says nothing of its settings', () => {
        expect(state({ set: ['file'], folders: ['/srv/lines'], append: false })).toBe('needs_setup');
        const older = forwarder({ folders: ['/srv/lines'] });
        delete older.config;
        expect(standingOf(facts({ plugin: older })).state).toBe('needs_setup');
    });
});

describe('the guide a plugin’s page links to', () => {
    const released = (id: string): ReleasedPlugin => ({
        id,
        state: 'current',
        released: { version: '1.0.0', digest: 'sha256:x' },
        installed: { version: '1.0.0', digest: 'sha256:x' },
    });
    const folder = 'https://github.com/reply-team/jason-ai/tree/main/plugins/';

    it('is the README of a package the release publishes, and a homepage elsewhere is a link of its own', () => {
        const reply = plugin({ id: 'reply', kind: 'provider', homepage: 'https://reply.io' });
        expect(guideOf(facts({ plugin: reply, released: released('reply') }))).toEqual({
            guide: `${folder}reply`,
            site: 'https://reply.io',
        });
        const ntfy = plugin({ id: 'ntfy', kind: 'notification', homepage: `${folder}ntfy` });
        expect(guideOf(facts({ plugin: ntfy, released: released('ntfy') }))).toEqual({
            guide: `${folder}ntfy`,
            site: null,
        });
    });

    it('links a published release’s own tag, and main only from a build that is no release', () => {
        const tag = (version: string) => `https://github.com/reply-team/jason-ai/tree/v${version}/plugins/`;
        const ntfy = plugin({ id: 'ntfy', kind: 'notification', homepage: `${folder}ntfy` });
        const reply = plugin({ id: 'reply', kind: 'provider', homepage: 'https://reply.io' });
        for (const version of ['0.52.5', '0.53.0-rc.1']) {
            expect(guideOf(facts({ plugin: ntfy, released: released('ntfy') }), version), version).toEqual({
                guide: `${tag(version)}ntfy`,
                site: null,
            });
            expect(guideOf(facts({ plugin: reply, released: released('reply') }), version), version).toEqual({
                guide: `${tag(version)}reply`,
                site: 'https://reply.io',
            });
        }
        // The runtime answers its version with the commit it was built from after a plus; a tag names none.
        const commit = '+e9566ccd0f3c4f0c8d6a1b2c3d4e5f60718293a4';
        for (const version of ['0.52.5', '0.52.5-rc.5'])
            expect(
                guideOf(facts({ plugin: ntfy, released: released('ntfy') }), version + commit).guide,
                version + commit,
            ).toBe(`${tag(version)}ntfy`);
        for (const version of ['0.52.5-dev', `0.53.0-dev${commit}`, '0.0.0-recorded', commit, null])
            expect(guideOf(facts({ plugin: ntfy, released: released('ntfy') }), version), String(version)).toEqual({
                guide: `${folder}ntfy`,
                site: null,
            });
    });

    it('is the homepage of a package the release does not publish, and nothing where it names none', () => {
        const own = plugin({ id: 'crm-notes', kind: 'subscriber', homepage: 'https://example.org/crm-notes' });
        expect(guideOf(facts({ plugin: own }))).toEqual({ guide: 'https://example.org/crm-notes', site: null });
        expect(guideOf(facts({ plugin: plugin({ id: 'bare', kind: 'subscriber' }) }))).toEqual({
            guide: null,
            site: null,
        });
    });
});

describe('the one list: its filters, its groups and its order', () => {
    const released = (id: string, state: string, version = '1.0.0'): ReleasedPlugin => ({
        id,
        state,
        released: { version, digest: 'sha256:r' },
        installed: state === 'not_installed' ? null : { version: '1.0.0', digest: 'sha256:x' },
    });
    const working = (id: string, name: string) =>
        plugin({ id, name, kind: 'provider', description: `${name}, described by its manifest.` });
    const broken = plugin({ id: 'broken', name: 'Broken', kind: 'provider', status: 'unavailable' });
    const off = plugin({ ...allowed, id: 'quiet', name: 'Quiet' });
    const catalog = [
        { id: 'pager', name: 'Pager', state: 'ready', kind: 'notification', tags: ['push', 'phone'] },
        { id: 'salesforce', name: 'Salesforce', state: 'coming_soon', kind: 'subscriber', tags: ['crm'] },
        { id: 'apollo', name: 'Apollo', state: 'coming_soon', kind: 'provider', tags: [] },
        { id: 'beta', name: 'Beta', state: 'coming_soon', kind: 'provider', tags: [] },
        // The catalog's own file may still say coming soon of a package this release publishes: it is not coming.
        { id: 'relay', name: 'Relay', state: 'coming_soon', kind: 'notification', tags: [] },
    ];
    const all = [
        facts({ plugin: working('alpha', 'Alpha'), released: released('alpha', 'current') }),
        facts({ plugin: working('beta', 'Beta'), released: released('beta', 'behind', '2.0.0') }),
        facts({ plugin: chat, channel: channel(), released: released('chat', 'behind', '1.1.0') }),
        facts({ plugin: broken }),
        facts({ plugin: off, channel: channel({ channel: 'quiet', on: false }) }),
    ];
    const releases = [
        released('alpha', 'current'),
        released('beta', 'behind', '2.0.0'),
        released('chat', 'behind', '1.1.0'),
        released('pager', 'not_installed'),
        released('relay', 'not_installed'),
    ];
    const rows = listOf(all, releases, catalog, { pager: 'Notifications as a push on your phone.' });
    const ids = (list: readonly ListRow[]) => list.map((each) => each.id);

    it('holds every installed plugin, then what the release publishes and is not installed, then what is coming', () => {
        expect(ids(rows)).toEqual([
            'broken',
            'chat',
            'beta',
            'quiet',
            'alpha',
            'pager',
            'relay',
            'salesforce',
            'apollo',
        ]);
        expect(rows.map((each) => groupOf(each))).toEqual([
            'needs_you',
            'needs_you',
            'update',
            'installed',
            'installed',
            'not_installed',
            'not_installed',
            'coming_soon',
            'coming_soon',
        ]);
        const pager = rows.find((each) => each.id === 'pager')!;
        expect(pager).toMatchObject({
            name: 'Pager',
            description: 'Notifications as a push on your phone.',
            kind: 'notification',
        });
        // Where the catalog was not read, the release's packages are drawn by their ids, and nothing is coming.
        const unread = listOf(all, releases, null, {});
        expect(ids(unread).slice(-2)).toEqual(['pager', 'relay']);
        expect(unread.at(-1)).toMatchObject({ name: 'relay', description: null, kind: null });
    });

    it('matches each state to its filter, an update to its own whatever the state, and Off to Working', () => {
        const by = (id: string) => filtersOf(rows.find((each) => each.id === id)!);
        expect(by('broken')).toEqual(['cannot_deliver']);
        expect(by('chat')).toEqual(['needs_setup', 'update']);
        expect(by('beta')).toEqual(['working', 'update']);
        expect(by('alpha')).toEqual(['working']);
        expect(by('quiet')).toEqual(['working']);
        expect(by('pager')).toEqual(['not_installed']);
        expect(by('salesforce')).toEqual(['coming_soon']);
        const failing = listOf(
            [facts({ plugin: allowed, channel: channel({ outcome: 'failed', reason: 'gone', at: 'a' }) })],
            null,
            null,
            {},
        );
        expect(filtersOf(failing[0]!)).toEqual(['cannot_deliver']);
    });

    it('counts each filter over the whole list, a zero included', () => {
        expect(countsOf(rows)).toEqual({
            needs_setup: 1,
            cannot_deliver: 1,
            update: 2,
            working: 3,
            not_installed: 2,
            coming_soon: 2,
        });
        expect(countsOf([])).toEqual({
            needs_setup: 0,
            cannot_deliver: 0,
            update: 0,
            working: 0,
            not_installed: 0,
            coming_soon: 0,
        });
    });

    it('shows a row when one ticked filter matches it, every filter but Coming soon at first', () => {
        const kindWord = (kind: string) => kind;
        expect([...defaultFilters()]).toEqual(['needs_setup', 'cannot_deliver', 'update', 'working', 'not_installed']);
        expect(ids(shownOf(rows, defaultFilters(), [], kindWord))).toEqual(ids(rows).slice(0, 7));
        expect(ids(shownOf(rows, new Set(['update']), [], kindWord))).toEqual(['chat', 'beta']);
        expect(ids(shownOf(rows, new Set(['needs_setup']), [], kindWord))).toEqual(['chat']);
        expect(ids(shownOf(rows, new Set(['coming_soon']), [], kindWord))).toEqual(['salesforce', 'apollo']);
        expect(ids(shownOf(rows, new Set(), [], kindWord))).toEqual([]);
    });

    it('offers one main act a row, with Update beside it where a row that needs the person has one', () => {
        const by = (id: string, canUpdate = true) =>
            rowActsOf(
                rows.find((each) => each.id === id)!,
                canUpdate,
            );
        expect(by('broken')).toEqual({ main: 'fix', update: false });
        expect(by('chat')).toEqual({ main: 'set_up', update: true });
        expect(by('chat', false)).toEqual({ main: 'set_up', update: false });
        expect(by('beta')).toEqual({ main: 'update', update: false });
        expect(by('beta', false)).toEqual({ main: 'open', update: false });
        expect(by('alpha')).toEqual({ main: 'open', update: false });
        expect(by('quiet')).toEqual({ main: 'open', update: false });
        expect(by('pager')).toEqual({ main: 'install', update: false });
        expect(by('salesforce')).toEqual({ main: null, update: false });
    });
});

describe('the search of the list', () => {
    const row = (id: string, name: string, description: string | null, kind: string | null, tags: string[] = []) =>
        ({ at: 'coming_soon', id, name, description, kind, tags }) as const satisfies ListRow;
    const kindWord = (kind: string) => ({ provider: 'Outreach', notification: 'Notifications' })[kind] ?? kind;
    const rows: ListRow[] = [
        row('pushover', 'Pushover', 'Notifications as a push on your phone.', 'notification', ['mobile']),
        row('slack', 'Slack', 'A message in a channel when Jason needs you.', 'notification'),
        row('push-crm', 'Push CRM', 'Contacts into a CRM.', 'provider'),
    ];
    const found = (text: string) =>
        shownOf(rows, new Set(['coming_soon']), searchWords(text), kindWord).map((each) => each.id);

    it('cuts the text into words, and a row matches only when every word is found, case ignored', () => {
        expect(searchWords('  Push   PHONE ')).toEqual(['push', 'phone']);
        expect(searchWords('   ')).toEqual([]);
        expect(found('push phone')).toEqual(['pushover']);
        expect(found('PUSH')).toEqual(['pushover', 'push-crm']);
        expect(found('slack phone')).toEqual([]);
    });

    it('finds a word inside a word, in the id, the kind’s word and the catalog’s keywords', () => {
        expect(found('ush')).toEqual(['pushover', 'push-crm']);
        expect(found('push-c')).toEqual(['push-crm']);
        expect(found('outreach')).toEqual(['push-crm']);
        expect(found('mobile')).toEqual(['pushover']);
    });

    it('puts a row whose name or id holds a word before one matched by its description alone', () => {
        expect(found('channel')).toEqual(['slack']);
        expect(found('crm')).toEqual(['push-crm']);
        expect(found('notifications')).toEqual(['pushover', 'slack']);
        const crm = [row('note', 'Notes', 'Facts to your CRM.', null), ...rows];
        expect(shownOf(crm, new Set(['coming_soon']), ['crm'], kindWord).map((each) => each.id)).toEqual([
            'push-crm',
            'note',
        ]);
    });

    it('leaves no row where nothing matches, and every row where nothing is typed', () => {
        expect(found('zendesk')).toEqual([]);
        expect(found('')).toEqual(['pushover', 'slack', 'push-crm']);
    });
});

describe('the count beside Plugins', () => {
    const behind: ReleasedPlugin = {
        id: 'x',
        state: 'behind',
        released: { version: '2.0.0', digest: 'sha256:r' },
        installed: { version: '1.0.0', digest: 'sha256:x' },
    };
    it('counts the plugins that wait on the person and those the release publishes newer, each once', () => {
        const notSetUp = Array.from({ length: 9 }, (_, n) => facts({ plugin: { ...chat, id: `chat-${n}` } }));
        expect(waitingOnPerson(notSetUp)).toBe(9);
        expect(waitingOnPerson([facts({ plugin: allowed, channel: channel(), released: behind })])).toBe(1);
        expect(waitingOnPerson([facts({ plugin: chat, released: behind })])).toBe(1);
        expect(waitingOnPerson([facts({ plugin: allowed, channel: channel() })])).toBe(0);
    });
});
