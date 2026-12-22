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
    comingSoon,
    factsOf,
    failerOf,
    guideOf,
    knownEnough,
    leftToDo,
    ordered,
    rowActOf,
    standingOf,
    waitingOnPerson,
    type Asked,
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

    it('takes the first that applies: Cannot deliver over Unavailable over Off over Working', () => {
        const failed = channel({ on: false, outcome: 'failed', reason: 'refused', at: '2026-10-16T09:00:00.000Z' });
        const unavailable = {
            ...allowed,
            status: 'unavailable',
            problems: [{ code: 'x', path: null, message: 'Fix it.' }],
        };
        expect(standingOf(facts({ plugin: unavailable, channel: failed })).state).toBe('cannot_deliver');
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
    it('puts a plugin not set up first, and counts none that is only not set up', () => {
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
        expect(waitingOnPerson(all)).toBe(0);
        expect(factsOf(null, null, null, [], {})).toEqual([]);
    });

    it('counts only a plugin the release publishes newer and one that cannot deliver, each once', () => {
        const behind: ReleasedPlugin = {
            id: 'chat',
            state: 'behind',
            released: { version: '1.0.3', digest: 'a' },
            installed: { version: '1.0.2', digest: 'b' },
        };
        const failed = channel({ outcome: 'failed', reason: 'refused', at: '2026-10-16T09:00:00.000Z' });
        const unavailable = { ...allowed, id: 'gone', status: 'unavailable', problems: [] };
        const all = [
            facts({ plugin: chat }),
            facts({ plugin: allowed, channel: channel(), released: behind }),
            facts({ plugin: { ...allowed, id: 'pager' }, channel: failed }),
            facts({ plugin: unavailable, channel: channel() }),
            facts({ plugin: { ...allowed, id: 'quiet' }, channel: channel({ on: false }) }),
        ];
        expect(all.map((each) => standingOf(each).state)).toEqual([
            'needs_setup',
            'working',
            'cannot_deliver',
            'unavailable',
            'off',
        ]);
        expect(waitingOnPerson(all)).toBe(2);
        // A plugin that cannot deliver and is published newer is one plugin to act on, not two.
        expect(waitingOnPerson([facts({ plugin: allowed, channel: failed, released: behind })])).toBe(1);
        expect(waitingOnPerson([facts({ plugin: chat, released: behind })])).toBe(1);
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

describe('the names the catalog says are coming soon', () => {
    const entry = (id: string, state: 'ready' | 'coming_soon') => ({ id, name: id.toUpperCase(), state });

    it('leaves out an id the page already lists as installed or offers to install, and keeps the rest', () => {
        const read = [
            entry('discord', 'coming_soon'),
            entry('pushover', 'coming_soon'),
            entry('salesforce', 'coming_soon'),
            entry('crm-notes', 'ready'),
        ];
        const installed = new Set(['discord']);
        const offered = new Set(['pushover']);
        expect(comingSoon(read, new Set([...installed, ...offered]))).toEqual(['SALESFORCE']);
        expect(comingSoon(read, new Set())).toEqual(['DISCORD', 'PUSHOVER', 'SALESFORCE']);
        expect(comingSoon([], new Set(['discord']))).toEqual([]);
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
        for (const version of ['0.52.5-dev', '0.0.0-recorded', '0.52.5+abc', null])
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
