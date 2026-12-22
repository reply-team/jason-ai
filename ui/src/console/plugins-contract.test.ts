import { describe, expect, it } from 'vitest';
import type { ListedPlugin, NotificationChannel, PluginConfig, PluginConfigEntry } from '../api/types';
import { fixtures } from '../test/fixtures';
import {
    bindingFields,
    declaredOf,
    deliveryOf,
    fieldOf,
    isOption,
    optionValueOf,
    settingsMissing,
    testedOf,
} from './plugins-contract';

const entry = (over: Partial<PluginConfigEntry> & Pick<PluginConfigEntry, 'key'>): PluginConfigEntry => ({
    label: over.key,
    secret: false,
    required: false,
    help: null,
    variable: null,
    destination_key: null,
    ...over,
});

const plugin = (config: PluginConfig | undefined, binding: Record<string, unknown> | null = null): ListedPlugin => ({
    id: 'chat',
    version: '1.0.0',
    kind: 'notification',
    name: null,
    description: null,
    homepage: null,
    digest: 'sha256:x',
    operations: [],
    capabilities: { exec: null, http: null, env: null, api: null, subscriptions: null },
    status: 'valid',
    problems: [],
    binding_schema: binding,
    ...(config === undefined ? {} : { config }),
});

const webhook = entry({
    key: 'webhook_id',
    label: 'Webhook id',
    required: true,
    destination_key: '{destination}_webhook_id',
});
const token = entry({
    key: 'token',
    label: 'Webhook token',
    secret: true,
    required: true,
    variable: 'CHAT_TOKEN',
    destination_key: '{destination}_token',
});

describe('the settings a plugin declares', () => {
    it('is nothing to draw from a runtime that does not say them, and none where the manifest declares no section', () => {
        expect(declaredOf(plugin(undefined))).toBeNull();
        expect(declaredOf(plugin({ declared: null, set: ['url'], variables: [], missing: null }))).toEqual([]);
    });

    it('reads each entry as set by its own key, a key its template makes, or its granted variable, never by a value', () => {
        const declared = declaredOf(
            plugin({ declared: [webhook, token], set: ['sales_webhook_id'], variables: ['CHAT_TOKEN'], missing: [] }),
        )!;
        expect(declared.map((each) => [each.entry.key, each.set, each.byVariable, each.writeKey])).toEqual([
            ['webhook_id', true, false, 'sales_webhook_id'],
            ['token', true, true, 'token'],
        ]);
    });

    it('writes a missing entry under the key the runtime says it will read', () => {
        const declared = declaredOf(
            plugin({
                declared: [webhook, token],
                set: [],
                variables: [],
                missing: ['sales_webhook_id', 'sales_token'],
            }),
        )!;
        expect(declared.map((each) => [each.set, each.missing, each.writeKey])).toEqual([
            [false, true, 'sales_webhook_id'],
            [false, true, 'sales_token'],
        ]);
        expect(
            settingsMissing(plugin({ declared: [webhook, token], set: [], variables: [], missing: ['sales_token'] })),
        ).toEqual(['Webhook token']);
    });

    it('takes a key equal to an entry before a template, as the runtime resolves one', () => {
        const url = entry({ key: 'url', label: 'Address', required: true, destination_key: '{destination}' });
        const declared = declaredOf(
            plugin(
                { declared: [url], set: ['URL'], variables: [], missing: [] },
                { type: 'object', properties: { destination: { type: 'string', pattern: '^[a-z][a-z0-9_-]{0,39}$' } } },
            ),
        )!;
        expect(declared[0]!.writeKey).toBe('URL');
    });

    it('draws a choice of exactly true and false as a switch, any other list as a choice, and a secret masked', () => {
        expect(fieldOf(entry({ key: 'a', values: ['true', 'false'] }))).toBe('switch');
        expect(fieldOf(entry({ key: 'a', values: ['false', 'true'] }))).toBe('choice');
        expect(fieldOf(entry({ key: 'a', values: ['eu', 'us'] }))).toBe('choice');
        expect(fieldOf(entry({ key: 'a', secret: true }))).toBe('secret');
        expect(fieldOf(entry({ key: 'a' }))).toBe('text');
    });
});

describe('a channel named with its binding', () => {
    it('asks for each text the binding schema declares, the required ones marked', () => {
        expect(
            bindingFields(
                plugin(undefined, {
                    type: 'object',
                    required: ['topic'],
                    properties: {
                        topic: { type: 'string' },
                        server: { type: 'string', enum: ['public', 'own'] },
                        count: { type: 'integer' },
                    },
                }),
            ),
        ).toEqual([
            { name: 'topic', label: 'Topic', required: true, values: null },
            { name: 'server', label: 'Server', required: false, values: ['public', 'own'] },
        ]);
        expect(bindingFields(plugin(undefined, null))).toEqual([]);
    });

    it('labels each text by the schema’s own title, else by the key’s words, whatever plugin it is', () => {
        const label = (name: string, property: object = {}) =>
            bindingFields(
                plugin(undefined, { type: 'object', properties: { [name]: { type: 'string', ...property } } }),
            )[0]?.label;
        expect(label('room')).toBe('Room');
        expect(label('webhook_url')).toBe('Webhook url');
        expect(label('reply-to')).toBe('Reply to');
        expect(label('chatId')).toBe('Chat id');
        // A key of separators alone has no words: it is shown as it is, so the field still has a name.
        for (const key of ['_', '--']) expect(label(key), key).toBe(key);
        expect(label('chat', { title: 'Chat or group' })).toBe('Chat or group');
        for (const title of ['', '  ', 7]) expect(label('chat', { title }), String(title)).toBe('Chat');
    });

    it('says under a field what the schema’s own description says of it, and nothing where it has none', () => {
        const help = (property: object) =>
            bindingFields(
                plugin(undefined, { type: 'object', properties: { chat: { type: 'string', ...property } } }),
            )[0]?.help;
        expect(help({ description: ' The chat’s id, as @userinfobot gives it. ' })).toBe(
            'The chat’s id, as @userinfobot gives it.',
        );
        for (const description of [undefined, '', '  ', 7]) expect(help({ description })).toBeUndefined();
    });

    it('asks for a text the shipped Slack, Telegram and ntfy take as a number or a text', () => {
        // Their manifests as the runtime answered them (DesktopCardSettingsTests): each required target is typed
        // [integer, string], since the settings file reads an id of digits back as a number.
        const shipped = fixtures['plugin.list/desktop-cards'].response.plugins;
        const fieldsOf = (id: string) => bindingFields(shipped.find((each) => each.id === id)!);
        expect(fieldsOf('slack')).toEqual([{ name: 'channel', label: 'Channel', required: true, values: null }]);
        expect(fieldsOf('telegram')).toEqual([{ name: 'chat', label: 'Chat', required: true, values: null }]);
        expect(fieldsOf('ntfy')).toEqual([
            { name: 'server', label: 'Server', required: false, values: null },
            { name: 'topic', label: 'Topic', required: true, values: null },
        ]);
    });
});

describe('what a channel did last, a test beside the last real notification', () => {
    const channel = (over: Partial<NotificationChannel>): NotificationChannel => ({
        channel: 'chat',
        kind: 'plugin',
        on: true,
        outcome: null,
        reason: null,
        code: null,
        class: null,
        at: null,
        ...over,
    });
    const line = (ts: string, outcome: string, code?: string) => ({
        id: 'jrn_1',
        ts,
        actor: { type: 'human', id: 'ada' },
        kind: 'notification_tested',
        key: 'chat',
        old: null,
        new: {
            notification_id: 'ntf_1',
            channel: { channel: 'chat', kind: 'plugin', outcome, ...(code ? { code } : {}) },
        },
        reason: null,
        campaign_id: null,
        work_item_id: null,
        contact_id: null,
        campaign_name: null,
        contact_name: null,
        work_item_kind: null,
        work_item_role: null,
        work_item_operation: null,
        actor_role: null,
    });

    it('takes the newest test line of each channel from a page that lists the newest first', () => {
        const tested = testedOf([
            line('2026-10-02T00:00:00Z', 'failed', 'unauthorized'),
            line('2026-10-01T00:00:00Z', 'delivered'),
        ]);
        expect(tested.get('chat')).toEqual({
            outcome: 'failed',
            code: 'unauthorized',
            reason: null,
            at: '2026-10-02T00:00:00Z',
            test: true,
        });
    });

    it('lets the newer of the two decide, so a failed test says Cannot deliver until a later real delivery', () => {
        const failedTest = {
            outcome: 'failed',
            code: 'unauthorized',
            reason: null,
            at: '2026-10-02T00:00:00Z',
            test: true,
        };
        const delivered = channel({ outcome: 'delivered', at: '2026-10-01T00:00:00Z' });
        expect(deliveryOf(delivered, failedTest)).toEqual(failedTest);
        const later = channel({ outcome: 'delivered', at: '2026-10-03T00:00:00Z' });
        expect(deliveryOf(later, failedTest)).toEqual({
            outcome: 'delivered',
            code: null,
            reason: null,
            at: '2026-10-03T00:00:00Z',
            test: false,
        });
        expect(deliveryOf(channel({}), null)).toBeNull();
        expect(deliveryOf(channel({}), failedTest)).toEqual(failedTest);
    });
});

describe('an option and where it stands', () => {
    const create = entry({ key: 'create_contacts', label: 'Create contacts', values: ['true', 'false'] });
    const stands = (value: string | null | undefined, set: string[]) =>
        optionValueOf(
            declaredOf(
                plugin({
                    declared: [{ ...create, ...(value === undefined ? {} : { value }) }],
                    set,
                    variables: [],
                    missing: [],
                }),
            )![0]!,
        );

    it('is an entry that takes only the texts it declares', () => {
        expect(isOption(create)).toBe(true);
        expect(isOption(token)).toBe(false);
    });

    it('stands at the declared text the runtime matched, unset with no value, and elsewhere with one it could not match', () => {
        expect(stands('true', ['create_contacts'])).toEqual({ at: 'value', value: 'true' });
        expect(stands(undefined, [])).toEqual({ at: 'unset' });
        expect(stands(null, ['create_contacts'])).toEqual({ at: 'elsewhere' });
    });
});
