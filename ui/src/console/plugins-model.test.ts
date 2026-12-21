import { describe, expect, it } from 'vitest';
import type { ListedPlugin, NotificationChannel, ReleasedPlugin, SubscriptionKind } from '../api/types';
import {
    askedOf,
    factsOf,
    leftToDo,
    ordered,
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
    released: null,
    kinds: [],
    settingsMissing: [],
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

    it('is Cannot deliver for a subscriber whose run is tried again', () => {
        const crm = plugin({ id: 'crm', kind: 'subscriber' });
        const kind: SubscriptionKind = {
            kind: 'message_sent_observed',
            chain: ['crm'],
            cursor: null,
            head: 'jrn_2',
            lag: 1,
            waiting_on: [],
            in_flight: { run: 'sbr_1', line: 'jrn_2', started_at: 'a', retry_at: 'b' },
            rest_until: null,
        };
        expect(standingOf(facts({ plugin: crm, kinds: [kind] })).undelivered).toEqual({
            what: 'retrying',
            kind: 'message_sent_observed',
            at: 'b',
        });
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

describe('what a plugin asks for', () => {
    it('lists each entry with what grants it: itself, or a star', () => {
        const starred = plugin({
            id: 'crm',
            kind: 'subscriber',
            capabilities: {
                exec: null,
                http: null,
                env: null,
                api: { requested: ['read'], granted: [] },
                subscriptions: { requested: ['a', 'b'], granted: ['*'] },
                files: { append: true, granted: [] },
            },
        });
        expect(askedOf(starred).map((each) => [each.capability, each.entry, each.grantedBy, each.grantable])).toEqual([
            ['api', 'read', null, true],
            ['subscriptions', 'a', '*', true],
            ['subscriptions', 'b', '*', true],
            ['files', '', null, false],
        ]);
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
            [channel()],
            null,
            [],
        );
        expect(ordered(all).map((each) => each.standing.state)).toEqual(['needs_setup', 'working']);
        expect(waitingOnPerson(all)).toBe(1);
        expect(factsOf(null, null, null, [])).toEqual([]);
    });
});

describe('what is left to do, said in one line', () => {
    const grant = (capability: Asked['capability'], entry: string): Missing => ({
        what: 'grant',
        asked: { capability, entry, granted: false, grantedBy: null, optional: false, grantable: true },
    });

    it('says the facts a plugin is not yet told as one count where it asks for more than one', () => {
        const kinds = ['message_sent_observed', 'inbound_reply_observed', 'suppression_added'];
        expect(
            leftToDo([grant('http', 'api.example.org'), ...kinds.map((kind) => grant('subscriptions', kind))]),
        ).toEqual([grant('http', 'api.example.org'), { what: 'kinds', count: 3 }]);
    });

    it('keeps one fact by its name, and says at most three things with the count of the rest', () => {
        expect(leftToDo([grant('subscriptions', 'suppression_added')])).toEqual([
            grant('subscriptions', 'suppression_added'),
        ]);
        const many = ['a.example', 'b.example', 'c.example', 'd.example', 'e.example'].map((host) =>
            grant('http', host),
        );
        expect(leftToDo(many)).toEqual([...many.slice(0, 3), { what: 'more', count: 2 }]);
    });
});
