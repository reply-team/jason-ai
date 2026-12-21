import type { ListedPlugin } from '../api/types';

// The Plugins page's one door to what the runtime cannot say or do yet: a manifest that declares its settings and which
// of them are set, a verb that sets or unsets one, a verb that names a notification channel with its binding, and a verb
// that sends one test notification. None of them exists in this version, so every member below answers that it has
// nothing, and the page draws a named placeholder where each would stand. When the runtime gains them, they are read
// and called here and nowhere else: the page's sections already ask this file.

/** One setting a plugin's manifest declares, and whether a value is set for it: never the value. */
export interface DeclaredSetting {
    key: string;
    label: string;
    secret: boolean;
    required: boolean;
    help: string | null;
    set: boolean;
}

export const contract = {
    /**
     * The settings a plugin declares, with which are set, as `plugin.list` would list them; null while it lists none,
     * which is every plugin today. The Settings section and the state word read this.
     */
    settings(plugin: ListedPlugin): DeclaredSetting[] | null {
        void plugin;
        return null;
    },
    /** Sets one setting of a plugin, its value on the verb's standard input; null while no verb sets one. */
    setSetting: null as ((pluginId: string, key: string, value: string) => Promise<void>) | null,
    /** Names a plugin as a notification channel with its binding; null while only the settings file can. */
    nameChannel: null as ((pluginId: string, binding: Record<string, string>) => Promise<void>) | null,
    /** Sends one test notification through a channel and answers its outcome; null while no verb sends one. */
    sendTest: null as ((channel: string) => Promise<{ outcome: string; reason: string | null }>) | null,
};

/** The labels of the declared settings a plugin still needs, required and not set; none while none are declared. */
export function settingsMissing(plugin: ListedPlugin): string[] {
    return (contract.settings(plugin) ?? []).filter((each) => each.required && !each.set).map((each) => each.label);
}
