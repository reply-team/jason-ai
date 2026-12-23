import { computed, signal } from '@preact/signals-react';
import type { PluginRegistry, SubscriptionKind, SubscriptionRun } from '../api/types';
import { info } from '../shell/shell';
import { settingsMissing, type Delivery } from './plugins-contract';
import { factsOf, waitingOnPerson } from './plugins-model';

// What the console holds of the installed plugins: the runtime's last `plugin.list` answer (or the registry a grant, a
// revoke or a reload answered), and the subscribed kinds, their runs, the failing plugins of their retried runs and the
// channels' tests the Plugins page read last. The sidebar's count and the page are drawn from these and from the runtime's report the console keeps
// (`shell.info`), through one model (`plugins-model.ts`); nothing here is kept anywhere else.

/** The plugins as the runtime listed them last; null before the first read answered. */
export const pluginRegistry = signal<PluginRegistry | null>(null);

/** The subscribed kinds as `subscription.list` answered last; empty before the page read them. */
export const subscribedKinds = signal<readonly SubscriptionKind[]>([]);

/** Each channel's newest test as the Plugins page read it from the journal, or as a test it sent answered. */
export const testedChannels = signal<ReadonlyMap<string, Delivery>>(new Map());

/** Each subscribed kind's runs, newest first, by the kind, as the Plugins page read them last; a kind not read is absent. */
export const kindRuns = signal<Readonly<Record<string, readonly SubscriptionRun[]>>>({});

/**
 * For a kind whose run is tried again, the plugin whose handler failed, as that run said, null where it named none; a kind
 * whose run was not read is absent.
 */
export const retryFailers = signal<Readonly<Record<string, string | null>>>({});

/** Every installed plugin with what was read of it. */
export const pluginFacts = computed(() =>
    factsOf(
        pluginRegistry.value,
        info.value?.notifications ?? null,
        info.value?.released_plugins ?? null,
        subscribedKinds.value,
        retryFailers.value,
        settingsMissing,
        kindRuns.value,
    ).map((facts) => ({ ...facts, tested: testedChannels.value.get(facts.plugin.id) ?? null })),
);

/** How many installed plugins wait on the person: the number beside Plugins in the sidebar. */
export const pluginsWaiting = computed(() => waitingOnPerson(pluginFacts.value));
