import type { ListedPlugin, NotificationsInfo, PluginRegistry } from '../api/types';

// The Plugins page's one door to the plugin settings and channel contract, which the runtime of this version does not
// carry yet: `plugin.list`'s `config` (what a manifest declares, which keys hold a value, which granted variables are
// present, and which required keys are missing, worked out by the runtime), `plugin.set_config` and `unset_config`,
// `notification.name` with a binding, `notification.test`, and the newest `notification_tested` line of a channel. The
// shapes below are that contract's. Until the runtime answers them every member says it has nothing, and the page draws
// a named placeholder where each would stand; when it does, they are read and called here and nowhere else.

/** One setting a plugin's manifest declares, as `plugin.list`'s `config.declared` lists it: never a value. */
export interface DeclaredSetting {
    key: string;
    label: string;
    secret: boolean;
    required: boolean;
    help: string | null;
    /** The granted environment variable read where the settings say nothing. */
    variable: string | null;
    /** The key read instead of `key` when the channel's binding names a destination, `{destination}` and a suffix. */
    destination_key: string | null;
    /** The texts it accepts, where it declares them: `["true","false"]` is drawn as a switch, any other list as a choice. */
    values?: string[] | null;
}

/** `plugin.list`'s `config` for one plugin, as the runtime gives it. */
export interface PluginConfig {
    /** The manifest's entries in its order; null where the manifest has no section. */
    declared: DeclaredSetting[] | null;
    /** Every key whose value in force is not empty, declared or not, a concrete key such as `sales_token` included. */
    set: string[];
    /** The entries' variables that are granted and present, by name. */
    variables: string[];
    /** Each required key the plugin will read that nothing gives, as the runtime works it out; null with no section. */
    missing: string[] | null;
}

/** What one channel did with a notification, as a notification line records it. */
export interface ChannelOutcome {
    channel: string;
    kind: 'toast' | 'plugin';
    outcome: 'delivered' | 'silenced' | 'failed' | 'not_attempted';
    code?: string;
    class?: string;
    reason?: string;
    detail?: string;
    receipt?: string;
    attempts?: number;
}

/** What `notification.test` answers: the test's id, whether the channel is on, and what it did. */
export interface TestAnswer {
    notification_id: string;
    on: boolean;
    channel: ChannelOutcome;
}

/** The newest `notification_tested` line of one channel: when it was written, and what the channel did. */
export interface TestedLine {
    at: string;
    notification_id: string;
    channel: ChannelOutcome;
}

export const contract = {
    /** `plugin.list`'s `config` for a plugin; null while the runtime lists none, which is every plugin today. */
    config(plugin: ListedPlugin): PluginConfig | null {
        void plugin;
        return null;
    },
    /** `plugin.set_config`: one setting's value, on the verb's standard input; answers the registry the reload left. */
    setConfig: null as ((pluginId: string, key: string, value: string) => Promise<PluginRegistry>) | null,
    /** `plugin.unset_config`: one setting taken out; answers the registry the reload left. */
    unsetConfig: null as ((pluginId: string, key: string) => Promise<PluginRegistry>) | null,
    /** `notification.name`: names a plugin as a channel with its binding, a JSON object; answers the channels. */
    nameChannel: null as ((channel: string, binding: Record<string, unknown>) => Promise<NotificationsInfo>) | null,
    /** `notification.test`: one test notification through one channel, answered whatever its outcome. */
    sendTest: null as ((channel: string) => Promise<TestAnswer>) | null,
    /** The newest `notification_tested` line of a channel, read from the journal by kind; null where there is none. */
    lastTest: null as ((channel: string) => Promise<TestedLine | null>) | null,
};

/** The declared entry a concrete key is read for: the entry of that key, else the one whose template ends it. */
export function entryOf(declared: readonly DeclaredSetting[], key: string): DeclaredSetting | null {
    const lower = key.toLowerCase();
    const own = declared.find((each) => each.key.toLowerCase() === lower);
    if (own !== undefined) return own;
    return (
        declared.find((each) => {
            const suffix = each.destination_key?.replace('{destination}', '');
            return suffix !== undefined && lower.length > suffix.length && lower.endsWith(suffix.toLowerCase());
        }) ?? null
    );
}

/** The labels of the required settings the runtime says are missing; none while it says nothing of settings. */
export function settingsMissing(plugin: ListedPlugin): string[] {
    const config = contract.config(plugin);
    if (config === null || config.missing === null) return [];
    return config.missing.map((key) => entryOf(config.declared ?? [], key)?.label ?? key);
}

/** The declared entries that offer a fixed set of texts: the plugin's options. */
export const optionsOf = (config: PluginConfig): DeclaredSetting[] =>
    (config.declared ?? []).filter((each) => (each.values?.length ?? 0) > 0);
