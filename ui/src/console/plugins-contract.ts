import type { JournalEntry, ListedPlugin, NotificationChannel, PluginConfigEntry } from '../api/types';

// The Plugins page's one door to a plugin's settings, to naming a notification channel and to a test notification: what
// `plugin.list` says of the settings a manifest declares (`config`), and the operations `plugin.set_config`,
// `plugin.unset_config`, `notification.name` and `notification.test`. A runtime from before them lists no `config`, and
// then the page draws a named placeholder where each part would stand. Everything here is a fact read from an answer:
// names and states, never a value, which no answer carries.

/** One declared setting as the page draws it: whether a value is in force, and the key a value is written under. */
export interface DeclaredSetting {
    entry: PluginConfigEntry;
    set: boolean;
    /** Given by its granted variable rather than by the settings file. */
    byVariable: boolean;
    /** Required, and the runtime says the key it will read holds nothing. */
    missing: boolean;
    /** The key a value goes under: the one the runtime will read where it says, else the one in force, else its own. */
    writeKey: string;
}

/** How a setting is drawn: a switch for exactly `true` and `false`, a choice for any other list, a masked or a plain text. */
export type Field = 'switch' | 'choice' | 'secret' | 'text';

export function fieldOf(entry: PluginConfigEntry): Field {
    const values = entry.values ?? null;
    if (values !== null && values.length === 2 && values[0] === 'true' && values[1] === 'false') return 'switch';
    if (values !== null) return 'choice';
    return entry.secret ? 'secret' : 'text';
}

const TEMPLATE = '{destination}';

/** The destination's pattern a binding schema declares, where it declares one this page can read. */
function destinationPattern(plugin: ListedPlugin): RegExp | null {
    const properties = (plugin.binding_schema?.['properties'] ?? null) as Record<string, { pattern?: unknown }> | null;
    const pattern = properties?.['destination']?.pattern;
    if (typeof pattern !== 'string') return null;
    try {
        return new RegExp(pattern.replace(/\\z$/, '$'));
    } catch {
        return null;
    }
}

/**
 * The entry a concrete key belongs to, as the runtime resolves one: an entry's own key, ignoring case, first; else a
 * template whose suffix the key ends with, the rest a destination the binding admits.
 */
function resolve(
    declared: readonly PluginConfigEntry[],
    key: string,
    destination: RegExp | null,
): PluginConfigEntry | null {
    const lower = key.toLowerCase();
    const own = declared.find((each) => each.key.toLowerCase() === lower);
    if (own !== undefined) return own;
    for (const each of declared) {
        const template = each.destination_key;
        if (template === null || !template.startsWith(TEMPLATE)) continue;
        const suffix = template.slice(TEMPLATE.length);
        if (!key.endsWith(suffix)) continue;
        const rest = key.slice(0, key.length - suffix.length);
        if (rest !== '' && (destination === null || destination.test(rest))) return each;
    }
    return null;
}

/**
 * The settings a plugin declares, each with whether it is set; null where the runtime does not say (it is older than
 * them), and none where the manifest declares no section.
 */
export function declaredOf(plugin: ListedPlugin): DeclaredSetting[] | null {
    const config = plugin.config;
    if (config === undefined) return null;
    const declared = config.declared ?? [];
    const destination = destinationPattern(plugin);
    const keysOf = (keys: readonly string[], entry: PluginConfigEntry) =>
        keys.filter((key) => resolve(declared, key, destination) === entry);
    return declared.map((entry) => {
        const missingKey = keysOf(config.missing ?? [], entry)[0];
        const setKey = keysOf(config.set, entry)[0];
        const byVariable = entry.variable !== null && config.variables.includes(entry.variable);
        return {
            entry,
            set: missingKey === undefined && (setKey !== undefined || byVariable),
            byVariable: setKey === undefined && byVariable,
            missing: missingKey !== undefined,
            writeKey: missingKey ?? setKey ?? entry.key,
        };
    });
}

/** Whether a setting is one of the plugin's options: an entry that takes only the texts it declares. */
export const isOption = (entry: PluginConfigEntry): boolean => (entry.values ?? null) !== null;

/**
 * Where an option stands: one of its declared texts, as the runtime matched the value in force; `unset` where no value is
 * in force; `elsewhere` where a value is in force that is none of them. For the switch, unset reads as off.
 */
export function optionValueOf(
    setting: DeclaredSetting,
): { at: 'value'; value: string } | { at: 'unset' | 'elsewhere' } {
    const value = setting.entry.value ?? null;
    if (value !== null && (setting.entry.values ?? []).includes(value)) return { at: 'value', value };
    return setting.set ? { at: 'elsewhere' } : { at: 'unset' };
}

/** The labels of the declared settings a plugin still needs: the required ones the runtime says hold nothing. */
export function settingsMissing(plugin: ListedPlugin): string[] {
    return (declaredOf(plugin) ?? []).filter((each) => each.missing).map((each) => each.entry.label);
}

/** An address by its setting's key, the one word a manifest has for it: `url`, or one that ends in `_url`. */
const addressKey = /(^|_)url$/i;

/**
 * What a plugin that can write to a file has been told of where its lines go: whether an address holds a value (a
 * setting whose key is `url` or ends in `_url`), and whether another setting does that is neither a secret nor an option,
 * as a file's path is. Null where the runtime does not say its settings, or its manifest has no section for them.
 */
export function placesSet(plugin: ListedPlugin): { address: boolean; other: boolean } | null {
    if (plugin.config?.declared == null) return null;
    const set = (declaredOf(plugin) ?? []).filter((each) => each.set);
    return {
        address: set.some((each) => addressKey.test(each.entry.key)),
        other: set.some((each) => !addressKey.test(each.entry.key) && !each.entry.secret && !isOption(each.entry)),
    };
}

/** One text a binding takes, as the plugin's binding schema declares it. */
export interface BindingField {
    /** The property's key, which the binding is sent under. */
    name: string;
    /** What a person reads: the property's own title, else its key in words. */
    label: string;
    /** The property's own description, where the schema has one: the author's words, shown as text only. */
    help?: string;
    required: boolean;
    values: string[] | null;
}

/** A schema's text for a property, trimmed; null where it has none, or one that is no text. */
const wordsOf = (value: unknown): string | null =>
    typeof value === 'string' && value.trim() !== '' ? value.trim() : null;

/**
 * Whether a binding schema's property takes a text: its type is `string`, or a list of types holding it, as a target
 * typed `[integer, string]` is, which the settings file may read back as a number.
 */
const takesText = (type: unknown): boolean => type === 'string' || (Array.isArray(type) && type.includes('string'));

/** A binding's key as a person reads it: its words apart, the first with a capital letter; as it is where it has none. */
function keyWords(key: string): string {
    const words = key
        .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
        .replace(/[_\-\s]+/g, ' ')
        .trim()
        .toLowerCase();
    return words === '' ? key : words.charAt(0).toUpperCase() + words.slice(1);
}

/** The texts a channel's binding asks for: each property of the plugin's binding schema that takes a text, in its order. */
export function bindingFields(plugin: ListedPlugin): BindingField[] {
    const schema = plugin.binding_schema ?? null;
    if (schema === null) return [];
    const properties = (schema['properties'] ?? {}) as Record<
        string,
        { type?: unknown; enum?: unknown; title?: unknown; description?: unknown }
    >;
    const required = Array.isArray(schema['required']) ? (schema['required'] as unknown[]) : [];
    return Object.entries(properties)
        .filter(([, property]) => takesText(property.type))
        .map(([name, property]) => ({
            name,
            label: wordsOf(property.title) ?? keyWords(name),
            ...(wordsOf(property.description) === null ? {} : { help: wordsOf(property.description)! }),
            required: required.includes(name),
            values: Array.isArray(property.enum)
                ? property.enum.filter((each): each is string => typeof each === 'string')
                : null,
        }));
}

/** What a channel did last, from a real notification or from a person's test. */
export interface Delivery {
    outcome: string;
    code: string | null;
    reason: string | null;
    at: string | null;
    test: boolean;
}

/** The newest test of each channel, from `notification_tested` lines listed the newest first. */
export function testedOf(lines: readonly JournalEntry[]): Map<string, Delivery> {
    const tested = new Map<string, Delivery>();
    for (const line of lines) {
        if (line.kind !== 'notification_tested') continue;
        const body = (line.new ?? {}) as {
            channel?: { channel?: unknown; outcome?: unknown; code?: unknown; reason?: unknown };
        };
        const outcome = body.channel;
        if (typeof outcome?.channel !== 'string' || typeof outcome.outcome !== 'string') continue;
        if (tested.has(outcome.channel)) continue;
        tested.set(outcome.channel, {
            outcome: outcome.outcome,
            code: typeof outcome.code === 'string' ? outcome.code : null,
            reason: typeof outcome.reason === 'string' ? outcome.reason : null,
            at: line.ts,
            test: true,
        });
    }
    return tested;
}

/**
 * What decides a channel's state: the newer of its last real notification and its newest test. A test older than the
 * last real delivery decides nothing; the runtime keeps nothing of a test for this.
 */
export function deliveryOf(channel: NotificationChannel, tested: Delivery | null): Delivery | null {
    const real: Delivery | null =
        channel.outcome === null
            ? null
            : { outcome: channel.outcome, code: channel.code, reason: channel.reason, at: channel.at, test: false };
    if (tested === null) return real;
    if (real === null || real.at === null) return tested;
    return tested.at !== null && Date.parse(tested.at) > Date.parse(real.at) ? tested : real;
}
