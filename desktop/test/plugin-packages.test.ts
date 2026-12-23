// The Plugins page's acts on packages and its reads of the catalog: each is one verb of the jason the desktop carries,
// run with a file and its arguments and never through a shell, with a plugin's id checked before anything runs, and each
// answers the CLI's own JSON as it printed it.

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { Cli, CliResult } from '../src/cli.ts';
import { loggedCli } from '../src/installation.ts';
import type { Logger } from '../src/log.ts';
import { ProviderKeys } from '../src/providers.ts';
import { installLimit, Setup } from '../src/setup.ts';
import { Refused } from '../src/setup-model.ts';
import { bench, fakeBox, memoryLog, type Bench } from './harness.ts';

interface Ran {
    args: string[];
    timeoutMs: number | undefined;
}

/** A CLI that records what it was asked and answers as `answer` says; `gate` holds a run until the test lets it go. */
function recordingCli(answer: (args: readonly string[]) => CliResult, gate?: (args: readonly string[]) => Promise<void>): { cli: Cli; ran: Ran[] } {
    const ran: Ran[] = [];
    return {
        ran,
        cli: {
            async run(args, options) {
                ran.push({ args: [...args], timeoutMs: options?.timeoutMs });
                await gate?.(args);
                return answer(args);
            },
        },
    };
}

const printed = (value: unknown, exit = 0): CliResult => ({ exit, stdout: `${JSON.stringify(value)}\n`, stderr: '' });

function setupOn(b: Bench, cli: Cli, options: { feed?: string | null; log?: Logger; over?: Partial<ConstructorParameters<typeof Setup>[0]> } = {}) {
    const log = options.log ?? memoryLog();
    return new Setup({
        paths: b.paths,
        cli: loggedCli(cli, log),
        programs: b.programs,
        keys: new ProviderKeys(b.paths.providerKeys, fakeBox),
        environment: {},
        log,
        bundleVersion: '0.52.5',
        runtimeVersion: () => '0.52.5',
        settings: () => ({ feed: options.feed ?? null, skillsDeployedFor: null, theme: null }),
        ...options.over,
    });
}

// What the real CLI prints for each verb, in its own shapes (PluginInstallResponse, PluginUpdateResponse,
// PluginRemoveResponse, PluginSearchResponse, PluginInfoResponse).
const installed = {
    id: 'hubspot',
    version: '1.0.3',
    directory: '/home/person/.jason/plugins/hubspot',
    digest: 'sha256:7d1c',
    files: 4,
    placed: 'new',
    load: 'activated',
    status: 'valid',
    problems: [],
    capabilities: { exec: null, http: { requested: ['api.hubapi.com'], granted: [] }, env: { requested: ['HUBSPOT_TOKEN'], granted: [] }, api: null, subscriptions: null },
    settings_file: '/home/person/.jason/config/settings.json',
};
const updated = { release: '0.52.5', plugins: [{ id: 'slack', installed: '1.0.1', published: '1.0.2', state: 'updated', reason: null }], load: 'activated' };
const removed = { id: 'slack', directory: '/home/person/.jason/plugins/slack', removed: true, load: 'activated', settings_kept: ['Plugins:Config:slack'], settings_file: '/home/person/.jason/config/settings.json' };
/**
 * The catalog's address as the CLI says it read the catalog from: taken from the CLI's one constant, the one place the
 * code writes it (ProductAddressTests), so no second copy could name another.
 */
const catalogAddress = /Uri Default \{ get; \} = new\("([^"]+)"\)/.exec(
    readFileSync(new URL('../../dotnet/src/Jason.Cli/Plugins/PluginCatalog.cs', import.meta.url), 'utf8'),
)![1]!;
const catalog = {
    catalog: catalogAddress,
    generated_at: '2026-12-20T10:00:00Z',
    plugins: [
        { id: 'hubspot', name: 'HubSpot', state: 'ready', kind: 'crm', tags: ['crm'] },
        { id: 'salesforce', name: 'Salesforce', state: 'coming_soon', kind: 'crm', tags: ['crm'] },
    ],
    skipped: 0,
};
const info = {
    catalog: catalogAddress,
    id: 'hubspot',
    name: 'HubSpot',
    description: 'Contacts and deals in HubSpot.',
    state: 'ready',
    kind: 'crm',
    author: 'Reply',
    source_type: 'official',
    category: 'crm',
    tags: ['crm'],
    version: '1.0.3',
    digest: 'sha256:7d1c',
    license: 'MIT',
    stars: null,
    repo: 'https://github.com/reply-team/jason-ai',
    path: 'plugins/hubspot',
    url: null,
    operations: ['crm.contact.upsert'],
    capabilities: { http: ['api.hubapi.com'], http_any_granted_host: false, exec: [], env: ['HUBSPOT_TOKEN'], api: ['read'], files: false, subscriptions: [] },
    install_command: 'jason plugin install hubspot',
};

const answers = (args: readonly string[]): CliResult => {
    const verb = args.slice(0, 2).join(' ');
    if (verb === 'plugin install') return printed(installed);
    if (verb === 'plugin update') return printed(updated);
    if (verb === 'plugin remove') return printed(removed);
    if (verb === 'plugin search') return printed(catalog);
    if (verb === 'plugin info') return printed(info);
    return { exit: 2, stdout: '', stderr: `not asked: ${verb}` };
};

test('Install, Update and Remove each run one verb of the CLI with the id as one argument, and answer the CLI’s own JSON', async (t) => {
    const b = bench(t);
    const { cli, ran } = recordingCli(answers);
    const setup = setupOn(b, cli);
    let changes = 0;
    setup.onChanged(() => (changes += 1));

    assert.deepEqual(await setup.installPlugin('hubspot'), installed);
    assert.deepEqual(await setup.updatePlugins(), updated);
    assert.deepEqual(await setup.updatePlugins('slack'), updated);
    assert.deepEqual(await setup.removePlugin('slack'), removed);

    assert.deepEqual(ran, [
        { args: ['plugin', 'install', 'hubspot'], timeoutMs: installLimit },
        { args: ['plugin', 'update'], timeoutMs: installLimit },
        { args: ['plugin', 'update', 'slack'], timeoutMs: installLimit },
        { args: ['plugin', 'remove', 'slack'], timeoutMs: undefined },
    ]);
    assert.equal(changes, 4, 'each act tells the page that what it lists may have changed');
});

test('Install and Update read the release from the feed the desktop’s settings name, as Connect’s install does; Remove reads no release', async (t) => {
    const b = bench(t);
    const { cli, ran } = recordingCli(answers);
    const setup = setupOn(b, cli, { feed: 'https://releases.example.test/manifest.json' });
    await setup.installPlugin('discord');
    await setup.updatePlugins();
    await setup.updatePlugins('discord');
    await setup.removePlugin('discord');
    assert.deepEqual(
        ran.map((each) => each.args),
        [
            ['plugin', 'install', 'discord', '--feed', 'https://releases.example.test/manifest.json'],
            ['plugin', 'update', '--feed', 'https://releases.example.test/manifest.json'],
            ['plugin', 'update', 'discord', '--feed', 'https://releases.example.test/manifest.json'],
            ['plugin', 'remove', 'discord'],
        ],
    );
});

test('the catalog is read whole with plugin search and one entry with plugin info; neither changes anything, so neither says a change', async (t) => {
    const b = bench(t);
    const { cli, ran } = recordingCli(answers);
    const setup = setupOn(b, cli);
    let changes = 0;
    setup.onChanged(() => (changes += 1));

    assert.deepEqual(await setup.pluginCatalog(), catalog);
    assert.deepEqual(await setup.pluginInfo('hubspot'), info);
    assert.deepEqual(
        ran.map((each) => each.args),
        [
            ['plugin', 'search'],
            ['plugin', 'info', 'hubspot'],
        ],
    );
    assert.equal(changes, 0);
});

test('a refusal the CLI prints as its envelope, or a body that says the reload was refused, is answered as printed, whatever the exit', async (t) => {
    const b = bench(t);
    const notPublished = { error: { code: 'plugin_not_published', message: 'This release publishes no package named mailchimp.', retryable: false } };
    const unreachable = { error: { code: 'runtime_unreachable', message: 'No runtime answered.', retryable: true } };
    const rejected = { ...removed, removed: false, load: 'rejected', error: { code: 'plugin_reload_rejected', message: 'A route names slack.', retryable: false }, routes: ['global default'] };
    const offline = { error: { code: 'plugin_catalog_unreachable', message: 'The plugin catalog could not be reached.', retryable: true } };
    const { cli } = recordingCli((args) => {
        const verb = args.slice(0, 2).join(' ');
        if (verb === 'plugin install') return printed(notPublished, 1);
        if (verb === 'plugin update') return printed(unreachable, 3);
        if (verb === 'plugin remove') return printed(rejected, 1);
        return printed(offline, 1);
    });
    const setup = setupOn(b, cli);
    assert.deepEqual(await setup.installPlugin('mailchimp'), notPublished);
    assert.deepEqual(await setup.updatePlugins('slack'), unreachable);
    assert.deepEqual(await setup.removePlugin('slack'), rejected);
    assert.deepEqual(await setup.pluginCatalog(), offline);
    assert.deepEqual(await setup.pluginInfo('hubspot'), offline);
});

test('a run that prints no JSON object is refused with what the CLI said, or with the desktop’s sentence where it said nothing', async (t) => {
    const b = bench(t);
    const cases: [CliResult, RegExp][] = [
        [{ exit: 2, stdout: '', stderr: "'x' is not a plugin's id.\nRun 'jason --help' for usage.\n" }, /is not a plugin's id/],
        [{ exit: -1, stdout: '', stderr: 'spawn ENOENT' }, /spawn ENOENT/],
        [{ exit: 0, stdout: 'not json\n', stderr: '' }, /not json/],
        [{ exit: 0, stdout: '[1,2]\n', stderr: '' }, /\[1,2\]/],
        [{ exit: 1, stdout: '', stderr: '' }, /jason plugin install hubspot did not answer/],
    ];
    for (const [result, said] of cases) {
        const setup = setupOn(b, recordingCli(() => result).cli);
        await assert.rejects(setup.installPlugin('hubspot'), (error: unknown) => error instanceof Refused && said.test(error.message), String(result.stdout || result.stderr));
    }
    const silent = setupOn(b, recordingCli(() => ({ exit: 1, stdout: '', stderr: '' })).cli);
    await assert.rejects(silent.pluginCatalog(), (error: unknown) => error instanceof Refused && /jason plugin search did not answer/.test(error.message));
    await assert.rejects(silent.updatePlugins(), (error: unknown) => error instanceof Refused && /jason plugin update did not answer/.test(error.message));
});

test('an id that is not a plain plugin id is refused before anything runs, by every member that takes one', async (t) => {
    const b = bench(t);
    const { cli, ran } = recordingCli(answers);
    const setup = setupOn(b, cli);
    let changes = 0;
    setup.onChanged(() => (changes += 1));
    const bad: unknown[] = ['', 'a', 'Slack', '../slack', 'slack/../x', 'slack ', ' slack', 'slack\n', 'slack; rm -rf ~', '$(id)', '--feed', '-h', '@args', 'slack&calc', 'a'.repeat(65), '1slack', 'slack_bot', 42, null, {}, ['slack']];
    for (const id of bad) {
        for (const [name, act] of [
            ['installPlugin', () => setup.installPlugin(id)],
            ['updatePlugins', () => setup.updatePlugins(id)],
            ['removePlugin', () => setup.removePlugin(id)],
            ['pluginInfo', () => setup.pluginInfo(id)],
        ] as const) {
            await assert.rejects(act(), (error: unknown) => error instanceof Refused && /not a plugin's id/.test(error.message), `${name}(${JSON.stringify(id)})`);
        }
    }
    assert.equal(ran.length, 0, 'nothing ran');
    assert.equal(changes, 0, 'a refusal changes nothing');
    // The longest id the CLI takes, and the shortest, are plain ids.
    await setup.installPlugin(`a${'b'.repeat(63)}`);
    await setup.installPlugin('ab');
    assert.deepEqual(ran.map((each) => each.args[2]), [`a${'b'.repeat(63)}`, 'ab']);
});

test('the acts on packages wait for one another and for every other change of the setup: two never run together', async (t) => {
    const b = bench(t);
    const held: (() => void)[] = [];
    const running: string[] = [];
    let together = 0;
    const { cli } = recordingCli(answers, (args) => {
        running.push(args[2] ?? '');
        together = Math.max(together, running.length);
        return new Promise<void>((resolve) =>
            held.push(() => {
                running.splice(running.indexOf(args[2] ?? ''), 1);
                resolve();
            }),
        );
    });
    const setup = setupOn(b, cli);
    const first = setup.installPlugin('discord');
    const second = setup.removePlugin('slack');
    const third = setup.updatePlugins('teams');
    for (let round = 0; round < 3; round += 1) {
        while (held.length === 0) await new Promise((resolve) => setImmediate(resolve));
        held.shift()!();
    }
    await Promise.all([first, second, third]);
    assert.equal(together, 1);
});

test('the id reaches the jason executable as one argument of its own, through the CLI the desktop carries', async (t) => {
    const b = bench(t);
    const setup = setupOn(b, b.cli);
    await setup.installPlugin('journal-forwarder');
    assert.deepEqual(
        b.record().filter((entry) => entry.name === 'jason').map((entry) => entry.args),
        [['plugin', 'install', 'journal-forwarder']],
    );
});

test('while the runtime is still the earlier version, Install and Update are refused with the restart to make and run nothing; Remove, the catalog and an entry are what they were', async (t) => {
    // The packages the carried jason places are this version's, and the earlier runtime refuses them: the plugin replaced
    // would fail until the runtime is restarted.
    const b = bench(t);
    const { cli, ran } = recordingCli(answers);
    let held: string | null = '0.52.5';
    const setup = setupOn(b, cli, { over: { runtimeVersion: () => '0.52.4+14315ba2', packagesHeld: () => held } });
    const refusal = {
        error: {
            code: 'runtime_restart_owed',
            message:
                "Jason’s runtime is still 0.52.4, and the plugins this application places are for Jason 0.52.5. Choose Restart Jason and Its Runtime to Finish the Update to 0.52.5 in the desktop's Jason menu, or in the menu of its icon in the tray, then try again.",
            retryable: true,
        },
    };
    assert.deepEqual(await setup.installPlugin('hubspot'), refusal);
    assert.deepEqual(await setup.updatePlugins(), refusal);
    assert.deepEqual(await setup.updatePlugins('slack'), refusal);
    assert.deepEqual(ran, []);
    assert.deepEqual(await setup.pluginCatalog(), catalog);
    assert.deepEqual(await setup.pluginInfo('hubspot'), info);
    assert.deepEqual(await setup.removePlugin('slack'), removed);
    held = null;
    assert.deepEqual(await setup.installPlugin('hubspot'), installed);
});
