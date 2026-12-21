import { signal } from '@preact/signals-react';
import type {
    JournalEntry,
    NotificationNameRequest,
    NotificationTestRequest,
    NotificationTestResponse,
    NotificationsInfo,
    PluginSetConfigRequest,
    PluginUnsetConfigRequest,
    PluginGrantRequest,
    PluginRegistry,
    ReloadReport,
    SubscriptionKind,
    SubscriptionRun,
    Page,
} from '../api/types';
import { t } from '../platform/i18n';
import type { MessageKey } from '../locale/en';
import { route } from '../router';
import * as shell from '../shell/shell';
import { relative, when } from '../time/format';
import { act, define } from './actions';
import { html, type Html } from './html';
import { bindingFields, declaredOf, deliveryOf, fieldOf, testedOf, type DeclaredSetting } from './plugins-contract';
import {
    askedOf,
    leftToDo,
    nameOf,
    notInstalled,
    ordered,
    standingOf,
    type Asked,
    type LeftToDo,
    type PluginFacts,
    type PluginState,
    type Standing,
} from './plugins-model';
import { packageActs, type Catalog, type PackageOutcome } from './plugins-seam';
import { pluginFacts, pluginRegistry, subscribedKinds, testedChannels } from './plugins-state';
import { here, messageOf } from './state';
import { readUnavailable } from './unavailable';

// The Plugins page and a plugin's own page: what each installed plugin is, the one state word that says whether it works
// and what it waits on, what it asks for with Allow and Take back, a notification plugin's switch and its last delivery,
// and what a subscriber writes, with its runs and its earlier facts sent again. Every fact is the runtime's or the
// desktop's; an act is one operation (`plugin.grant`, `plugin.revoke`, `plugin.reload`, `notification.enable` and
// `disable`, `subscription.runs` and `rewind`, `plugin.set_config` and `unset_config`, `notification.name` and `test`) or
// one member of the desktop's seam (`plugins-seam.ts`). A runtime that does not yet say a plugin's settings gets a named
// placeholder where the settings, the naming of a channel and the test stand (`plugins-contract.ts`).

/** The catalog as the desktop read it; null where it carries no catalog or has not answered. */
const catalog = signal<Catalog | null>(null);
/** What the page is doing, by the act's key; null while nothing. */
const busy = signal<string | null>(null);
/** What the last act refused, in the runtime's or the desktop's words; null when nothing was refused. */
const failure = signal<string | null>(null);
/** What the last act did, in one line; null when it said nothing. */
const said = signal<string | null>(null);
/** The kind whose runs are shown, and what was read of them. */
const history = signal<{ kind: string; runs: SubscriptionRun[] | null } | null>(null);
/** The confirmation of sending earlier facts again, with what the person chose; null while it is not asked. */
const rewind = signal<{ kind: string; since: string } | null>(null);
/** The removal asked and not confirmed yet, by the plugin's id. */
const removing = signal<string | null>(null);
/** The page's reads in order: an answer to an earlier read never overwrites a later one's. */
let reads = 0;

/** Forgets what the page held, for a console mounted afresh. */
export function resetPluginsPage(): void {
    reads++;
    catalog.value = null;
    busy.value = null;
    failure.value = null;
    said.value = null;
    history.value = null;
    rewind.value = null;
    removing.value = null;
    subscribedKinds.value = [];
    testedChannels.value = new Map();
}

const acts = () => packageActs(here().desktop);

/**
 * Reads what the page draws: the plugins (with the routes the mode strip reads beside them), the runtime's report, the
 * subscribed kinds where a subscriber is installed, and the desktop's catalog where it carries one.
 */
export async function readPlugins(): Promise<void> {
    const mine = ++reads;
    const api = here().api;
    await Promise.all([readUnavailable(api), shell.load(api)]);
    if (mine !== reads) return;
    const subscriber = pluginRegistry.value?.plugins.some((each) => each.kind === 'subscriber') ?? false;
    // A channel's tests are read only from a runtime that says a plugin's settings, which is the one that sends them.
    const testable =
        pluginRegistry.value?.plugins.some((each) => each.kind === 'notification' && each.config !== undefined) ??
        false;
    const list = acts().catalog;
    await Promise.all([
        subscriber
            ? api
                  .call<Page<SubscriptionKind>>('subscription.list')
                  .then((page) => {
                      if (mine === reads) subscribedKinds.value = page.items;
                  })
                  .catch(() => undefined)
            : Promise.resolve(),
        testable
            ? api
                  .call<Page<JournalEntry>>('journal.list', { kind: 'notification_tested', limit: 50 })
                  .then((page) => {
                      if (mine === reads) testedChannels.value = testedOf(page.items);
                  })
                  .catch(() => undefined)
            : Promise.resolve(),
        list === null
            ? Promise.resolve()
            : list()
                  .then((answer) => {
                      // A catalog that cannot be read (offline, say) is no catalog: the release's own list stands in.
                      if (mine === reads) catalog.value = 'error' in answer ? null : answer;
                  })
                  .catch(() => undefined),
    ]);
}

/** Runs one act of the page's: one at a time, its refusal said, and what it says after it. */
async function run(key: string, work: () => Promise<string | null>): Promise<void> {
    if (busy.value !== null) return;
    busy.value = key;
    failure.value = null;
    said.value = null;
    try {
        said.value = await work();
    } catch (error) {
        failure.value = messageOf(error);
    } finally {
        busy.value = null;
    }
}

/** What a package act printed, said as the page says it: a refusal is thrown, so it is said as one. */
function settled(outcome: PackageOutcome, done: string): string {
    if (outcome.error) throw new Error(outcome.error.message || outcome.error.code || t('plugins.act.refused'));
    const failed = ('plugins' in outcome ? (outcome.plugins ?? []) : []).filter((each) => each.state === 'failed');
    if (failed.length > 0)
        throw new Error(
            failed.map((each) => t('plugins.update.failed', { id: each.id, reason: each.reason ?? '' })).join(' '),
        );
    return 'load' in outcome && outcome.load === 'at_next_start' ? `${done} ${t('plugins.act.atNextStart')}` : done;
}

const page = (id?: string) => here().dock.page({ screen: 'plugins', ...(id === undefined ? {} : { id }) });

define('plugins.open', ([id]) => {
    if (typeof id === 'string') {
        history.value = null;
        rewind.value = null;
        removing.value = null;
        page(id);
    }
});
define('plugins.back', () => page());
define(
    'plugins.reload',
    () =>
        void run('reload', async () => {
            const answer = await here().api.call<PluginRegistry>('plugin.reload', {}, 'write');
            pluginRegistry.value = answer;
            return answer.last_reload?.activated === false ? null : t('plugins.reload.done');
        }),
);
define('plugins.grant', ([id, capability, entry, grant]) => {
    if (typeof id !== 'string' || typeof capability !== 'string' || typeof entry !== 'string') return;
    const body: PluginGrantRequest = { plugin_id: id, capability, entry };
    void run(`grant:${capability}:${entry}`, async () => {
        pluginRegistry.value = await here().api.call<PluginRegistry>(
            grant === true ? 'plugin.grant' : 'plugin.revoke',
            body,
            'write',
        );
        return null;
    });
});
define('plugins.switch', ([id, on]) => {
    if (typeof id !== 'string') return;
    void run(`switch:${id}`, async () => {
        const answer = await here().api.call<NotificationsInfo>(
            on === true ? 'notification.enable' : 'notification.disable',
            { channel: id },
            'write',
        );
        shell.patchNotifications(answer);
        return null;
    });
});
/** The group of controls an act's button stands in: the setting's row, or the binding's form. */
const groupOf = (element: Element, selector: string): HTMLElement | null => element.closest<HTMLElement>(selector);

function setConfig(id: string, key: string, value: string, label: string, field: HTMLInputElement | null): void {
    const body: PluginSetConfigRequest = { plugin_id: id, key, value };
    void run(`config:${key}`, async () => {
        pluginRegistry.value = await here().api.call<PluginRegistry>('plugin.set_config', body, 'write');
        if (field !== null) field.value = '';
        return t('plugins.settings.saved', { label });
    });
}
define('plugins.setConfig', ([id, key, label], element) => {
    if (typeof id !== 'string' || typeof key !== 'string' || typeof label !== 'string') return;
    // The value is read from its field at the press and never kept by the page: a secret is in no signal.
    const field = groupOf(element, '[role="group"]')?.querySelector<HTMLInputElement | HTMLSelectElement>(
        '[data-setting]',
    );
    if (!field || field.value === '') return;
    setConfig(id, key, field.value, label, field instanceof HTMLInputElement ? field : null);
});
define('plugins.setValue', ([id, key, value, label]) => {
    if (typeof id === 'string' && typeof key === 'string' && typeof value === 'string' && typeof label === 'string')
        setConfig(id, key, value, label, null);
});
define('plugins.unsetConfig', ([id, key, label]) => {
    if (typeof id !== 'string' || typeof key !== 'string' || typeof label !== 'string') return;
    const body: PluginUnsetConfigRequest = { plugin_id: id, key };
    void run(`config:${key}`, async () => {
        pluginRegistry.value = await here().api.call<PluginRegistry>('plugin.unset_config', body, 'write');
        return t('plugins.settings.cleared', { label });
    });
});
define('plugins.name', ([id], element) => {
    if (typeof id !== 'string') return;
    const form = groupOf(element, '[data-binding-form]');
    const binding: Record<string, string> = {};
    for (const field of form?.querySelectorAll<HTMLInputElement | HTMLSelectElement>('[data-binding]') ?? [])
        if (field.value !== '') binding[field.dataset['binding']!] = field.value;
    const body: NotificationNameRequest = { channel: id, binding };
    void run(`name:${id}`, async () => {
        shell.patchNotifications(await here().api.call<NotificationsInfo>('notification.name', body, 'write'));
        return t('plugins.channel.named');
    });
});
define('plugins.test', ([id]) => {
    if (typeof id !== 'string') return;
    const body: NotificationTestRequest = { channel: id };
    void run(`test:${id}`, async () => {
        const answer = await here().api.call<NotificationTestResponse>('notification.test', body, 'write');
        const outcome = answer.channel;
        const next = new Map(testedChannels.value);
        next.set(id, {
            outcome: outcome.outcome,
            code: outcome.code ?? null,
            reason: outcome.reason ?? null,
            at: new Date().toISOString(),
            test: true,
        });
        testedChannels.value = next;
        return null;
    });
});
define('plugins.history', ([kind]) => {
    if (typeof kind !== 'string') return;
    if (history.value?.kind === kind) {
        history.value = null;
        return;
    }
    history.value = { kind, runs: null };
    void here()
        .api.call<Page<SubscriptionRun>>('subscription.runs', { kind })
        .then((answer) => {
            if (history.value?.kind === kind) history.value = { kind, runs: answer.items };
        })
        .catch((error: unknown) => {
            if (history.value?.kind === kind) {
                history.value = null;
                failure.value = messageOf(error);
            }
        });
});
define('plugins.rewindAsk', ([kind]) => {
    rewind.value = { kind: typeof kind === 'string' ? kind : '', since: '' };
});
define('plugins.rewindCancel', () => (rewind.value = null));
define('plugins.rewindKind', (_args, element) => {
    if (rewind.value && element instanceof HTMLSelectElement) rewind.value = { ...rewind.value, kind: element.value };
});
define('plugins.rewindSince', (_args, element) => {
    if (rewind.value && element instanceof HTMLInputElement) rewind.value = { ...rewind.value, since: element.value };
});
define('plugins.rewind', ([id]) => {
    const asked = rewind.value;
    if (asked === null || typeof id !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(asked.since)) return;
    const kinds =
        asked.kind === ''
            ? subscribedKinds.value.filter((each) => each.chain.includes(id)).map((each) => each.kind)
            : [asked.kind];
    const since = startOfDay(asked.since);
    void run('rewind', async () => {
        const api = here().api;
        const answers: SubscriptionKind[] = [];
        for (const kind of kinds)
            answers.push(await api.call<SubscriptionKind>('subscription.rewind', { kind, since }, 'write'));
        subscribedKinds.value = subscribedKinds.value.map(
            (each) => answers.find((answer) => answer.kind === each.kind) ?? each,
        );
        rewind.value = null;
        return t('plugins.rewind.done', { kinds: kinds.map(kindWords).join(', ') });
    });
});
define('plugins.install', ([id]) => {
    const install = acts().install;
    if (typeof id !== 'string' || install === null) return;
    void run(`install:${id}`, async () => {
        const done = settled(await install(id), t('plugins.install.done'));
        await readPlugins();
        return done;
    });
});
define('plugins.update', ([id]) => {
    const update = acts().update;
    if (update === null) return;
    void run(`update:${typeof id === 'string' ? id : 'all'}`, async () => {
        const done = settled(await (typeof id === 'string' ? update(id) : update()), t('plugins.update.done'));
        await readPlugins();
        return done;
    });
});
define('plugins.removeAsk', ([id]) => {
    if (typeof id === 'string') removing.value = id;
});
define('plugins.removeCancel', () => (removing.value = null));
define('plugins.remove', ([id]) => {
    const remove = acts().remove;
    if (typeof id !== 'string' || remove === null) return;
    void run(`remove:${id}`, async () => {
        const done = settled(await remove(id), t('plugins.remove.done'));
        removing.value = null;
        await readPlugins();
        page();
        return done;
    });
});

/** A day the person chose, as the moment it starts on their clock, with its offset: what `subscription.rewind` takes. */
function startOfDay(day: string): string {
    const [year, month, date] = day.split('-').map(Number) as [number, number, number];
    const start = new Date(year, month - 1, date);
    const minutes = -start.getTimezoneOffset();
    if (minutes === 0) return `${day}T00:00:00Z`;
    const sign = minutes > 0 ? '+' : '-';
    const abs = Math.abs(minutes);
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${day}T00:00:00${sign}${pad(Math.floor(abs / 60))}:${pad(abs % 60)}`;
}

// ---------------------------------------------------------------------------------------------------------------------
// Words

const zone = (): string => Intl.DateTimeFormat().resolvedOptions().timeZone;

const kindKey = (kind: string): MessageKey =>
    kind === 'notification'
        ? 'plugins.kind.notification'
        : kind === 'subscriber'
          ? 'plugins.kind.subscriber'
          : 'plugins.kind.provider';

const stateWords: Readonly<Record<PluginState, MessageKey>> = {
    needs_setup: 'plugins.state.needsSetup',
    cannot_deliver: 'plugins.state.cannotDeliver',
    unavailable: 'plugins.state.unavailable',
    off: 'plugins.state.off',
    working: 'plugins.state.working',
};

const tones: Readonly<Record<PluginState, string>> = {
    needs_setup: 'amber',
    cannot_deliver: 'red',
    unavailable: 'red',
    off: 'gray',
    working: 'green',
};

const knownKinds: Readonly<Record<string, MessageKey>> = {
    message_sent_observed: 'plugins.fact.message_sent_observed',
    provider_send_observed: 'plugins.fact.provider_send_observed',
    message_bounce_observed: 'plugins.fact.message_bounce_observed',
    inbound_reply_observed: 'plugins.fact.inbound_reply_observed',
    reply_classified: 'plugins.fact.reply_classified',
    suppression_added: 'plugins.fact.suppression_added',
};

/** A journal kind as a person reads it where the page knows it; else its own name. */
export const kindWords = (kind: string): string => {
    const key = knownKinds[kind];
    return key === undefined ? kind : t(key);
};

const list = (parts: string[]): string => new Intl.ListFormat('en', { type: 'conjunction' }).format(parts);

function askedWords(asked: Asked): { title: string; hint: string | null } {
    switch (asked.capability) {
        case 'http':
            return {
                title: t('plugins.ask.http', { host: asked.entry }),
                hint: asked.entry === '*' ? t('plugins.ask.httpStar') : null,
            };
        case 'exec':
            return { title: t('plugins.ask.exec', { program: asked.entry }), hint: null };
        case 'api':
            return {
                title:
                    asked.entry === 'read' ? t('plugins.ask.apiRead') : t('plugins.ask.api', { family: asked.entry }),
                hint: asked.entry === 'read' ? t('plugins.ask.apiReadHint') : null,
            };
        case 'subscriptions':
            return { title: t('plugins.ask.subscription', { fact: kindWords(asked.entry) }), hint: null };
        case 'env':
            return { title: t('plugins.ask.env', { name: asked.entry }), hint: t('plugins.ask.envHint') };
        case 'files':
            return { title: t('plugins.ask.files'), hint: t('plugins.ask.filesHint') };
    }
}

function missingWords(missing: LeftToDo): string {
    if (missing.what === 'kinds') return t('plugins.missing.kinds', { n: String(missing.count) });
    if (missing.what === 'more') return t('plugins.missing.more', { n: String(missing.count) });
    if (missing.what === 'setting') return t('plugins.missing.setting', { label: missing.label });
    if (missing.what === 'channel') return t('plugins.missing.channel');
    const asked = missing.asked;
    switch (asked.capability) {
        case 'http':
            return t('plugins.missing.http', { host: asked.entry });
        case 'exec':
            return t('plugins.missing.exec', { program: asked.entry });
        case 'subscriptions':
            return t('plugins.missing.subscription', { fact: kindWords(asked.entry) });
        case 'files':
            return t('plugins.missing.files');
        default:
            return t('plugins.missing.api', { family: asked.entry });
    }
}

/** The one line under a plugin's state word on the list. */
function lineOf(facts: PluginFacts, standing: Standing, now: Date): string {
    switch (standing.state) {
        case 'needs_setup':
            return t('plugins.line.needsSetup', { what: list(leftToDo(standing.missing).map(missingWords)) });
        case 'cannot_deliver': {
            const why = standing.undelivered;
            if (why?.what === 'binding')
                return t('plugins.line.binding', { detail: why.detail ?? t('plugins.line.noDetail') });
            if (why?.what === 'retrying')
                return t('plugins.line.retrying', {
                    fact: kindWords(why.kind),
                    when: why.at === null ? '' : relative(new Date(why.at), now),
                });
            return t('plugins.line.failed', {
                when: why?.what === 'failed' && why.at !== null ? when(new Date(why.at), now, zone()) : '',
                reason: why?.what === 'failed' && why.reason !== null ? why.reason : t('plugins.line.noDetail'),
            });
        }
        case 'unavailable':
            return standing.problems[0] ?? t('plugins.line.noDetail');
        case 'off':
            return t('plugins.line.off');
        case 'working':
            return workingLine(facts, now);
    }
}

function workingLine(facts: PluginFacts, now: Date): string {
    const { plugin, channel, kinds } = facts;
    if (plugin.kind === 'notification')
        return channel?.outcome === 'delivered' && channel.at !== null
            ? t('plugins.line.delivered', { when: when(new Date(channel.at), now, zone()) })
            : t('plugins.line.nothingSent');
    if (plugin.kind === 'subscriber') {
        const told = plugin.capabilities.subscriptions?.requested.length ?? 0;
        const waiting = kinds.reduce((sum, kind) => sum + kind.lag, 0);
        return waiting === 0
            ? t('plugins.line.writes', { n: String(told) })
            : t('plugins.line.writesWaiting', { n: String(told), waiting: String(waiting) });
    }
    return t('plugins.line.performs', { n: String(plugin.operations.length) });
}

/** The one act of a row: what the state asks of the person, or Update where the release publishes a newer package. */
function rowAct(facts: PluginFacts, standing: Standing): Html {
    const id = facts.plugin.id;
    const pressing = busy.value !== null;
    switch (standing.state) {
        case 'needs_setup':
            return html`<button class="btn p" type="button" ${act('plugins.open', id)}>
                ${t('plugins.act.setUp')}
            </button>`;
        case 'cannot_deliver':
        case 'unavailable':
            return html`<button class="btn" type="button" ${act('plugins.open', id)}>${t('plugins.act.fix')}</button>`;
        case 'off':
            return html`<button
                class="btn"
                type="button"
                ${pressing ? html`disabled` : null}
                ${act('plugins.switch', id, true)}
            >
                ${t('plugins.act.turnOn')}
            </button>`;
        case 'working':
            return standing.update !== null && acts().update !== null
                ? html`<button
                      class="btn"
                      type="button"
                      ${pressing ? html`disabled` : null}
                      ${act('plugins.update', id)}
                  >
                      ${t('plugins.act.update')}
                  </button>`
                : html`<button class="btn" type="button" ${act('plugins.open', id)}>${t('plugins.act.open')}</button>`;
    }
}

const pill = (standing: Standing): Html =>
    html`<span class="pillc ${tones[standing.state]}">${t(stateWords[standing.state])}</span>`;

/** The line under the header: how many plugins are loaded and since when, and whether the last reload was accepted. */
function reloadLine(registry: PluginRegistry, now: Date): Html {
    const loaded = t('plugins.reload.loaded', {
        n: String(registry.plugins.length),
        ago: relative(new Date(registry.snapshot.loaded_at), now),
    });
    const last = registry.last_reload;
    if (last === null || last.activated)
        return html`<p class="pl-reload">${loaded} ${last === null ? null : t('plugins.reload.accepted')}</p>`;
    return html`<div class="note am" role="alert">
        <p>${loaded} ${t('plugins.reload.rejected')}</p>
        <ul class="pl-reasons">
            ${refusals(last).map((each) => html`<li>${each}</li>`)}
        </ul>
    </div>`;
}

function refusals(report: ReloadReport): string[] {
    return [
        ...report.candidates.flatMap((each) =>
            each.problems.map((problem) => `${each.id ?? each.directory}: ${problem.message}`),
        ),
        ...report.routes.map((each) => each.message),
        ...report.subscriptions.map((each) => each.message),
    ];
}

const notes = (): Html =>
    html`${failure.value === null ? null : html`<div class="note am" role="alert">${failure.value}</div>`}
    ${said.value === null ? null : html`<div class="note" role="status">${said.value}</div>`}`;

// ---------------------------------------------------------------------------------------------------------------------
// The list

export function pluginsView(): Html {
    const at = route.value;
    const id = at.screen === 'plugins' ? at.id : undefined;
    if (id !== undefined) return pluginView(id);
    const registry = pluginRegistry.value;
    const now = new Date();
    const rows = ordered(pluginFacts.value);
    const waiting = rows.filter((each) =>
        ['needs_setup', 'cannot_deliver', 'unavailable'].includes(each.standing.state),
    );
    const behind = rows.filter((each) => each.standing.update !== null).length;
    const update = acts().update;
    return html`<div class="pl-page">
        <header class="pl-head">
            <div>
                <h1>${t('plugins.title')}</h1>
                <p>${t('plugins.lede')}</p>
            </div>
            <div class="pl-acts">
                ${
                    update !== null && behind > 0
                        ? html`<button
                              class="btn"
                              type="button"
                              ${busy.value !== null ? html`disabled` : null}
                              ${act('plugins.update')}
                          >
                              ${t('plugins.act.updateAll', { n: String(behind) })}
                          </button>`
                        : null
                }
                <button
                    class="btn"
                    type="button"
                    ${busy.value !== null ? html`disabled` : null}
                    ${act('plugins.reload')}
                >
                    ${t('plugins.act.reload')}
                </button>
            </div>
        </header>
        ${notes()}
        ${registry === null ? html`<div class="empty">${t('plugins.reading')}</div>` : reloadLine(registry, now)}
        ${
            registry === null
                ? null
                : html`<section class="pl-card" aria-labelledby="pl-installed">
                      <div class="pl-hd">
                          <h2 id="pl-installed">${t('plugins.installed')}</h2>
                          <span
                              >${waiting.length > 0 ? t('plugins.installed.waiting', { n: String(waiting.length) }) : null}</span
                          >
                      </div>
                      ${
                          rows.length === 0
                              ? html`<p class="empty">${t('plugins.installed.none')}</p>`
                              : html`<ul class="pl-rows">
                                    ${rows.map(
                                        ({ facts, standing }) =>
                                            html`<li class="pl-row" data-state="${standing.state}">
                                                <div class="pl-who">
                                                    <div class="pl-name">
                                                        <button
                                                            class="pl-link"
                                                            type="button"
                                                            ${act('plugins.open', facts.plugin.id)}
                                                        >
                                                            ${nameOf(facts.plugin)}
                                                        </button>
                                                    </div>
                                                    <div class="pl-meta">
                                                        ${t(kindKey(facts.plugin.kind))} · ${facts.plugin.version}
                                                    </div>
                                                </div>
                                                <div class="pl-what">
                                                    ${pill(standing)}
                                                    ${
                                                        standing.update === null
                                                            ? null
                                                            : html`<span class="pillc blue"
                                                                  >${t('plugins.updateMark', { version: standing.update })}</span
                                                              >`
                                                    }
                                                    <div class="pl-line">${lineOf(facts, standing, now)}</div>
                                                </div>
                                                ${rowAct(facts, standing)}
                                            </li>`,
                                    )}
                                </ul>`
                      }
                  </section>`
        }
        ${catalogView()}
    </div>`;
}

function catalogView(): Html | null {
    const install = acts().install;
    const installed = new Set(pluginRegistry.value?.plugins.map((each) => each.id) ?? []);
    const listed = catalog.value;
    const offered =
        listed !== null
            ? listed.plugins
                  .filter((each) => each.state === 'ready' && !installed.has(each.id))
                  .map((each) => ({ id: each.id, name: each.name, kind: each.kind as string | null }))
            : notInstalled(shell.info.value?.released_plugins ?? null).map((each) => ({
                  id: each.id,
                  name: each.id,
                  kind: null,
              }));
    const soon = listed?.plugins.filter((each) => each.state === 'coming_soon').map((each) => each.name) ?? [];
    if (offered.length === 0 && soon.length === 0) return null;
    return html`<section class="pl-card" aria-labelledby="pl-catalog">
        <div class="pl-hd">
            <h2 id="pl-catalog">${t('plugins.catalog')}</h2>
            <span>${t('plugins.catalog.hint')}</span>
        </div>
        <div class="pl-tiles">
            ${offered.map(
                (each) =>
                    html`<div class="pl-tile">
                        <div class="pl-name">${each.name}</div>
                        ${each.kind === null ? null : html`<div class="pl-meta">${t(kindKey(each.kind))}</div>`}
                        ${
                            install === null
                                ? html`<div class="pl-line">
                                      ${t('plugins.catalog.command')} <code>jason plugin install ${each.id}</code>
                                  </div>`
                                : html`<div>
                                      <button
                                          class="btn"
                                          type="button"
                                          ${busy.value !== null ? html`disabled` : null}
                                          ${act('plugins.install', each.id)}
                                      >
                                          ${t('plugins.act.install')}
                                      </button>
                                  </div>`
                        }
                    </div>`,
            )}
        </div>
        ${soon.length === 0 ? null : html`<p class="pl-soon">${t('plugins.catalog.soon', { names: list(soon) })}</p>`}
    </section>`;
}

// ---------------------------------------------------------------------------------------------------------------------
// A plugin's own page

function pluginView(id: string): Html {
    const facts = pluginFacts.value.find((each) => each.plugin.id === id);
    const crumb = html`<nav class="pl-crumb" aria-label="${t('plugins.crumb')}">
        <button class="pl-link" type="button" ${act('plugins.back')}>${t('plugins.title')}</button>
        <span aria-hidden="true">/</span>
        <span>${facts === undefined ? id : nameOf(facts.plugin)}</span>
    </nav>`;
    if (facts === undefined)
        return html`<div class="pl-page">
            ${crumb}
            ${
                pluginRegistry.value === null
                    ? html`<div class="empty">${t('plugins.reading')}</div>`
                    : html`<div class="note am" role="alert">${t('plugins.gone', { id })}</div>`
            }
        </div>`;
    const { plugin } = facts;
    const standing = standingOf(facts);
    const name = nameOf(plugin);
    const remove = acts().remove;
    const steps = standing.state === 'needs_setup';
    const sections: ((n: number | null) => Html)[] =
        plugin.kind === 'subscriber'
            ? [(n) => writesView(facts, n), (n) => settingsView(facts, n), (n) => accessView(facts, n)]
            : plugin.kind === 'notification'
              ? [
                    (n) => settingsView(facts, n),
                    (n) => accessView(facts, n),
                    (n) => channelView(facts, n),
                    (n) => checkView(facts, n),
                ]
              : [(n) => settingsView(facts, n), (n) => accessView(facts, n)];
    return html`<div class="pl-page">
        ${crumb}
        <header class="pl-head">
            <div>
                <div class="pl-title">
                    <h1>${name}</h1>
                    ${pill(standing)}
                </div>
                ${plugin.description === null ? null : html`<p>${plugin.description}</p>`}
                <p class="pl-meta">
                    ${t(kindKey(plugin.kind))} · ${t('plugins.version', { version: plugin.version })}
                    ${
                        plugin.homepage === null
                            ? null
                            : html`·
                                  <a href="${plugin.homepage}" target="_blank" rel="noreferrer"
                                      >${t('plugins.guide')}</a
                                  >`
                    }
                </p>
            </div>
            <div class="pl-acts">
                ${
                    remove === null
                        ? null
                        : html`<button
                              class="btn"
                              type="button"
                              ${busy.value !== null ? html`disabled` : null}
                              ${act('plugins.removeAsk', id)}
                          >
                              ${t('plugins.act.remove')}
                          </button>`
                }
            </div>
        </header>
        ${
            removing.value === id
                ? html`<div class="pl-confirm" role="group" aria-label="${t('plugins.remove.title', { name })}">
                      <p>${t('plugins.remove.ask', { name })}</p>
                      <div class="pl-acts">
                          <button class="btn p" type="button" ${act('plugins.remove', id)}>
                              ${t('plugins.act.remove')}
                          </button>
                          <button class="btn" type="button" ${act('plugins.removeCancel')}>
                              ${t('plugins.act.cancel')}
                          </button>
                      </div>
                  </div>`
                : null
        }
        ${notes()}
        ${
            standing.problems.length === 0
                ? null
                : html`<div class="note am" role="alert">${standing.problems.map((each) => html`<p>${each}</p>`)}</div>`
        }
        ${
            standing.undelivered === null
                ? null
                : html`<div class="note am" role="alert">
                      ${lineOf(facts, { ...standing, state: 'cannot_deliver' }, new Date())}
                  </div>`
        }
        ${sections.map((section, at) => section(steps ? at + 1 : null))}
        <p class="pl-foot">${footWords(facts)}</p>
    </div>`;
}

function footWords(facts: PluginFacts): string {
    const digest = t('plugins.foot.digest', { digest: facts.plugin.digest.replace(/^sha256:/, '').slice(0, 12) });
    const released = facts.released;
    const standing =
        released === null
            ? t('plugins.foot.notReleased')
            : released.state === 'current'
              ? t('plugins.foot.current')
              : released.state === 'behind'
                ? t('plugins.foot.behind', { version: released.released.version })
                : t('plugins.foot.differs');
    return `${digest} · ${standing}`;
}

/** A section of a plugin's page: a card with its heading, numbered where the page is a list of steps. */
function card(key: string, title: string, hint: string | null, n: number | null, body: Html): Html {
    return html`<section class="pl-card" aria-labelledby="pl-s-${key}">
        <div class="pl-hd">
            ${n === null ? null : html`<span class="pl-num" aria-hidden="true">${n}</span>`}
            <h2 id="pl-s-${key}">${title}</h2>
            ${hint === null ? null : html`<span>${hint}</span>`}
        </div>
        ${body}
    </section>`;
}

/** The settings a plugin declares, each with its state and its control; a placeholder from a runtime that says none. */
function settingsView(facts: PluginFacts, n: number | null): Html {
    const declared = declaredOf(facts.plugin);
    const name = nameOf(facts.plugin);
    if (declared === null)
        return card(
            'settings',
            t('plugins.settings'),
            null,
            n,
            html`<div class="pl-body" data-placeholder="settings">
                <p>${t('plugins.settings.placeholder', { name })}</p>
            </div>`,
        );
    if (declared.length === 0)
        return card(
            'settings',
            t('plugins.settings'),
            null,
            n,
            html`<p class="pl-body">
                ${
                    facts.plugin.config?.declared === null
                        ? t('plugins.settings.undeclared', { name })
                        : t('plugins.settings.none', { name })
                }
            </p>`,
        );
    const left = declared.filter((each) => each.missing).length;
    return card(
        'settings',
        t('plugins.settings'),
        left === 0 ? t('plugins.settings.complete') : t('plugins.settings.left', { n: String(left) }),
        n,
        html`${declared.map((each) => settingRow(facts.plugin.id, each))}`,
    );
}

/**
 * One declared setting: its label and help, the package author's words drawn as text and never as markup or a link;
 * whether a value is in force; and its control. No value is ever shown, a secret's included: none is read.
 */
function settingRow(id: string, setting: DeclaredSetting): Html {
    const { entry } = setting;
    const field = fieldOf(entry);
    const pressing = busy.value !== null ? html`disabled` : null;
    const fieldId = `pl-setting-${id}-${entry.key}`;
    const save = html`<button
        class="btn p"
        type="button"
        ${pressing}
        ${act('plugins.setConfig', id, setting.writeKey, entry.label)}
    >
        ${setting.set ? t('plugins.settings.replace') : t('plugins.settings.save')}
    </button>`;
    const control =
        field === 'switch'
            ? html`<span class="pl-acts">
                  <button
                      class="btn"
                      type="button"
                      ${pressing}
                      ${act('plugins.setValue', id, setting.writeKey, 'true', entry.label)}
                  >
                      ${t('plugins.settings.on')}
                  </button>
                  <button
                      class="btn"
                      type="button"
                      ${pressing}
                      ${act('plugins.setValue', id, setting.writeKey, 'false', entry.label)}
                  >
                      ${t('plugins.settings.off')}
                  </button>
              </span>`
            : field === 'choice'
              ? html`<span class="pl-acts">
                    <select id="${fieldId}" class="sel" data-setting aria-label="${entry.label}">
                        ${(entry.values ?? []).map((value) => html`<option value="${value}">${value}</option>`)}
                    </select>
                    ${save}
                </span>`
              : html`<span class="pl-acts">
                    <input
                        id="${fieldId}"
                        class="inp"
                        type="${field === 'secret' ? 'password' : 'text'}"
                        autocomplete="off"
                        spellcheck="false"
                        data-setting
                        aria-label="${entry.label}"
                    />
                    ${save}
                </span>`;
    const state = setting.set
        ? { words: t('plugins.settings.set'), tone: 'green' }
        : field === 'switch'
          ? { words: t('plugins.settings.unsetOff'), tone: 'gray' }
          : { words: t('plugins.settings.notSet'), tone: setting.missing ? 'amber' : 'gray' };
    return html`<div class="pl-line-row" role="group" aria-label="${entry.label}">
        <div>
            <div>
                ${entry.label}${entry.required ? html` <span class="pl-hint">${t('plugins.settings.required')}</span>` : null}
            </div>
            ${entry.help === null ? null : html`<div class="pl-hint">${entry.help}</div>`}
            ${
                setting.byVariable && entry.variable !== null
                    ? html`<div class="pl-hint">${t('plugins.settings.byVariable', { name: entry.variable })}</div>`
                    : null
            }
        </div>
        <span class="pillc ${state.tone}">${state.words}</span>
        ${control}
        ${
            setting.set && !setting.byVariable
                ? html`<button
                      class="btn"
                      type="button"
                      ${pressing}
                      ${act('plugins.unsetConfig', id, setting.writeKey, entry.label)}
                  >
                      ${t('plugins.settings.clear')}
                  </button>`
                : null
        }
    </div>`;
}

/** Everything the manifest asks for, as sentences, each with Allow or Take back. */
function accessView(facts: PluginFacts, n: number | null): Html {
    const asked = askedOf(facts.plugin);
    const id = facts.plugin.id;
    const notAllowed = asked.filter((each) => !each.granted && !each.optional).length;
    const hint =
        asked.length === 0
            ? null
            : notAllowed === 0
              ? t('plugins.access.complete')
              : t('plugins.access.left', {
                    n: String(notAllowed),
                    of: String(asked.filter((each) => !each.optional).length),
                });
    return card(
        'access',
        t('plugins.access'),
        hint,
        n,
        asked.length === 0
            ? html`<p class="pl-body">${t('plugins.access.none', { name: nameOf(facts.plugin) })}</p>`
            : html`<p class="pl-body">${t('plugins.access.lede', { name: nameOf(facts.plugin) })}</p>
                  ${asked.map((each) => {
                      const words = askedWords(each);
                      const key = `grant:${each.capability}:${each.entry}`;
                      const pressing = busy.value !== null ? html`disabled` : null;
                      return html`<div class="pl-line-row" role="group" aria-label="${words.title}">
                          <div>
                              <div>${words.title}</div>
                              ${words.hint === null ? null : html`<div class="pl-hint">${words.hint}</div>`}
                          </div>
                          <span class="pillc ${each.granted ? 'green' : each.optional ? 'gray' : 'amber'}">
                              ${each.granted ? t('plugins.access.allowed') : t('plugins.access.notAllowed')}
                          </span>
                          ${
                              !each.grantable
                                  ? html`<span class="pl-hint">${t('plugins.access.inSettings')}</span>`
                                  : each.granted
                                    ? html`<button
                                          class="btn"
                                          type="button"
                                          ${pressing}
                                          data-key="${key}"
                                          ${act('plugins.grant', id, each.capability, each.grantedBy ?? each.entry, false)}
                                      >
                                          ${t('plugins.act.takeBack')}
                                      </button>`
                                    : html`<button
                                          class="btn ${each.optional ? '' : 'p'}"
                                          type="button"
                                          ${pressing}
                                          data-key="${key}"
                                          ${act('plugins.grant', id, each.capability, each.entry, true)}
                                      >
                                          ${t('plugins.act.allow')}
                                      </button>`
                          }
                      </div>`;
                  })}`,
    );
}

/** A notification plugin's switch, or the placeholder for naming it where no channel names it yet. */
function channelView(facts: PluginFacts, n: number | null): Html {
    const name = nameOf(facts.plugin);
    const channel = facts.channel;
    const title = t('plugins.channel', { name });
    if (channel === null && facts.plugin.config === undefined)
        return card(
            'channel',
            title,
            t('plugins.channel.notNamed'),
            n,
            html`<div class="pl-body" data-placeholder="channel">
                <p>${t('plugins.channel.placeholder', { name })}</p>
            </div>`,
        );
    if (channel === null) return card('channel', title, t('plugins.channel.notNamed'), n, namingView(facts));
    return card(
        'channel',
        title,
        channel.on ? t('plugins.channel.on') : t('plugins.channel.off'),
        n,
        html`<div class="pl-line-row">
            <div>
                <div>${t('plugins.channel.send')}</div>
                <div class="pl-hint">${t('plugins.channel.hint')}</div>
            </div>
            <button
                class="btn"
                type="button"
                role="switch"
                aria-checked="${channel.on ? 'true' : 'false'}"
                aria-label="${t('plugins.channel.send')}"
                ${busy.value !== null ? html`disabled` : null}
                ${act('plugins.switch', facts.plugin.id, !channel.on)}
            >
                ${channel.on ? t('plugins.channel.turnOff') : t('plugins.channel.turnOn')}
            </button>
        </div>`,
    );
}

/** The texts a channel's binding asks for, and the act that names the plugin as a channel with them. */
function namingView(facts: PluginFacts): Html {
    const id = facts.plugin.id;
    const fields = bindingFields(facts.plugin);
    return html`<div class="pl-body" data-binding-form>
        <p>${t('plugins.channel.nameLede', { name: nameOf(facts.plugin) })}</p>
        ${
            fields.length === 0
                ? null
                : html`<div class="pl-fields">
                      ${fields.map((field) => {
                          const fieldId = `pl-binding-${id}-${field.name}`;
                          return html`<label for="${fieldId}"
                                  >${field.name}${field.required ? html` <span class="pl-hint">${t('plugins.settings.required')}</span>` : null}</label
                              >
                              ${
                                  field.values === null
                                      ? html`<input
                                            id="${fieldId}"
                                            class="inp"
                                            type="text"
                                            autocomplete="off"
                                            data-binding="${field.name}"
                                        />`
                                      : html`<select id="${fieldId}" class="sel" data-binding="${field.name}">
                                            <option value=""></option>
                                            ${field.values.map((value) => html`<option value="${value}">${value}</option>`)}
                                        </select>`
                              }`;
                      })}
                  </div>`
        }
        <div>
            <button
                class="btn p"
                type="button"
                ${busy.value !== null ? html`disabled` : null}
                ${act('plugins.name', id)}
            >
                ${t('plugins.channel.name')}
            </button>
        </div>
    </div>`;
}

/** The last delivery's result, a person's test beside it where it is the newer, and the test's act. */
function checkView(facts: PluginFacts, n: number | null): Html {
    const channel = facts.channel;
    const now = new Date();
    const last = channel === null ? null : deliveryOf(channel, facts.tested ?? null);
    const at = last?.at == null ? '' : when(new Date(last.at), now, zone());
    const sentence =
        last === null
            ? t('plugins.check.nothing')
            : last.outcome === 'delivered'
              ? t(last.test ? 'plugins.check.testDelivered' : 'plugins.check.delivered', { when: at })
              : last.outcome === 'failed'
                ? t(last.test ? 'plugins.check.testFailed' : 'plugins.check.failed', {
                      when: at,
                      reason: last.reason ?? last.code ?? t('plugins.line.noDetail'),
                  })
                : t(last.test ? 'plugins.check.testNotAttempted' : 'plugins.check.notAttempted', {
                      reason: last.reason ?? last.outcome,
                  });
    const testable = facts.plugin.config !== undefined;
    return card(
        'check',
        t('plugins.check'),
        null,
        n,
        html`<div class="pl-body">
            <p>${sentence}</p>
            ${
                testable
                    ? html`<div>
                          <button
                              class="btn"
                              type="button"
                              ${busy.value !== null || channel === null ? html`disabled` : null}
                              ${act('plugins.test', facts.plugin.id)}
                          >
                              ${t('plugins.check.test')}
                          </button>
                      </div>`
                    : html`<p class="pl-hint" data-placeholder="test-message">${t('plugins.check.placeholder')}</p>`
            }
        </div>`,
    );
}

/** What a subscriber writes: one row per kind it is told about, its state, its runs, and its earlier facts sent again. */
function writesView(facts: PluginFacts, n: number | null): Html {
    const id = facts.plugin.id;
    const kinds = facts.kinds;
    const waiting = kinds.reduce((sum, kind) => sum + kind.lag, 0);
    const shown = history.value;
    const asked = rewind.value;
    const now = new Date();
    const stateOf = (kind: SubscriptionKind): { words: string; tone: string } =>
        kind.waiting_on.length > 0
            ? { words: t('plugins.writes.held'), tone: 'red' }
            : kind.in_flight?.retry_at != null
              ? { words: t('plugins.writes.retrying'), tone: 'red' }
              : kind.lag > 0
                ? { words: t('plugins.writes.waiting', { n: String(kind.lag) }), tone: 'amber' }
                : { words: t('plugins.writes.upToDate'), tone: 'green' };
    const body =
        kinds.length === 0
            ? html`<p class="pl-body">${t('plugins.writes.none')}</p>`
            : html`<div class="pl-table">
                  <table class="t">
                      <thead>
                          <tr>
                              <th scope="col">${t('plugins.writes.when')}</th>
                              <th scope="col">${t('plugins.writes.state')}</th>
                              <th scope="col"><span class="pl-sr">${t('plugins.writes.acts')}</span></th>
                          </tr>
                      </thead>
                      <tbody>
                          ${kinds.map((kind) => {
                              const state = stateOf(kind);
                              const open = shown?.kind === kind.kind;
                              return html`<tr>
                                      <td>${kindWords(kind.kind)}</td>
                                      <td><span class="pillc ${state.tone}">${state.words}</span></td>
                                      <td class="acts">
                                          <button
                                              class="btn sm"
                                              type="button"
                                              aria-expanded="${open ? 'true' : 'false'}"
                                              ${act('plugins.history', kind.kind)}
                                          >
                                              ${t('plugins.writes.history')}
                                          </button>
                                      </td>
                                  </tr>
                                  ${
                                      open
                                          ? html`<tr class="pl-runs">
                                                <td colspan="3">${runsView(shown.runs, now)}</td>
                                            </tr>`
                                          : null
                                  }`;
                          })}
                      </tbody>
                  </table>
              </div>`;
    return card(
        'writes',
        t('plugins.writes'),
        waiting === 0 ? t('plugins.writes.nothingWaiting') : t('plugins.writes.waitingAll', { n: String(waiting) }),
        n,
        html`${body}
        ${
            kinds.length === 0
                ? null
                : asked === null
                  ? html`<div class="pl-line-row">
                        <p>${t('plugins.rewind.lede')}</p>
                        <button
                            class="btn"
                            type="button"
                            ${busy.value !== null ? html`disabled` : null}
                            ${act('plugins.rewindAsk')}
                        >
                            ${t('plugins.act.rewind')}
                        </button>
                    </div>`
                  : rewindView(id, kinds, asked)
        }`,
    );
}

function runsView(runs: SubscriptionRun[] | null, now: Date): Html {
    if (runs === null) return html`<p class="pl-hint">${t('plugins.runs.reading')}</p>`;
    if (runs.length === 0) return html`<p class="pl-hint">${t('plugins.runs.none')}</p>`;
    return html`<ul class="pl-runlist">
        ${runs.map(
            (each) =>
                html`<li>
                    ${when(new Date(each.started_at), now, zone())} · ${t(runKey(each.status))}
                    ${each.failure === null ? null : html` · ${each.failure.code}`}
                </li>`,
        )}
    </ul>`;
}

const runKey = (status: string): MessageKey =>
    status === 'succeeded'
        ? 'plugins.runs.succeeded'
        : status === 'failed'
          ? 'plugins.runs.failed'
          : status === 'running'
            ? 'plugins.runs.running'
            : 'plugins.runs.superseded';

function rewindView(id: string, kinds: readonly SubscriptionKind[], asked: { kind: string; since: string }): Html {
    const others = [...new Set(kinds.flatMap((kind) => kind.chain).filter((each) => each !== id))];
    const ready = /^\d{4}-\d{2}-\d{2}$/.test(asked.since);
    return html`<div class="pl-confirm" role="group" aria-label="${t('plugins.rewind.title')}">
        <p>${t('plugins.rewind.ask')}</p>
        ${others.length === 0 ? null : html`<p class="pl-hint">${t('plugins.rewind.others', { ids: list(others) })}</p>`}
        <div class="pl-fields">
            <label for="pl-rewind-kind">${t('plugins.rewind.which')}</label>
            <select id="pl-rewind-kind" class="sel" data-change="plugins.rewindKind">
                <option value="" ${asked.kind === '' ? html`selected` : null}>${t('plugins.rewind.every')}</option>
                ${kinds.map(
                    (kind) =>
                        html`<option value="${kind.kind}" ${asked.kind === kind.kind ? html`selected` : null}>
                            ${kindWords(kind.kind)}
                        </option>`,
                )}
            </select>
            <span id="pl-rewind-since">${t('plugins.rewind.since')}</span>
            <input
                aria-labelledby="pl-rewind-since"
                class="inp"
                type="date"
                value="${asked.since}"
                data-input="plugins.rewindSince"
                data-change="plugins.rewindSince"
            />
        </div>
        <div class="pl-acts">
            <button
                class="btn p"
                type="button"
                ${ready && busy.value === null ? null : html`disabled`}
                ${act('plugins.rewind', id)}
            >
                ${t('plugins.act.sendAgain')}
            </button>
            <button class="btn" type="button" ${act('plugins.rewindCancel')}>${t('plugins.act.cancel')}</button>
        </div>
    </div>`;
}
