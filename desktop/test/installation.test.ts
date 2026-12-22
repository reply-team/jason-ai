import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, lstatSync, mkdirSync, readdirSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { AgentFolderUnowned, ownAgentFolder } from '../src/chat-agent-folder.ts';
import { DataNewerRefused, dataNewerRefusalIn, LayoutRefused, layoutRefusalIn, loggedCli, startInstallation, StartFailed } from '../src/installation.ts';
import { SkillsGate } from '../src/skills-gate.ts';
import type { DesktopSettings } from '../src/settings.ts';
import { bench, memoryLog, type Bench } from './harness.ts';

const bundleVersion = '0.34.0-rc.1';

async function start(b: Bench, settings: DesktopSettings = { feed: null, skillsDeployedFor: null, theme: null }, extra: { ownChatFolder?: (chat: string, records: string) => boolean | void; gate?: SkillsGate; held?: boolean; cli?: (cli: Bench['cli']) => Bench['cli'] } = {}) {
    const log = memoryLog();
    const saved: DesktopSettings[] = [];
    const { cli: wrap, ...deps } = extra;
    const started = await startInstallation({
        cli: loggedCli(wrap ? wrap(b.cli) : b.cli, log),
        paths: b.paths,
        log,
        bundle: join(b.root, 'bundle'),
        bundleVersion,
        settings,
        saveSettings: (next) => void saved.push(next),
        programs: b.programs,
        ...deps,
    });
    return { started, log, saved, verbs: b.record().filter((entry) => entry.name === 'jason').map((entry) => entry.args) };
}

function runtimeAlreadyUp(b: Bench): void {
    mkdirSync(join(b.paths.data, 'run'), { recursive: true });
    writeFileSync(b.paths.runFile, JSON.stringify({ base_url: 'http://127.0.0.1:41234', token: 't' }));
}

test('with no runtime up, the desktop starts one through jason runtime start and loads the pairing link', async (t) => {
    const b = bench(t);
    const { started, verbs, saved } = await start(b, { feed: 'http://127.0.0.1:9/manifest.json', skillsDeployedFor: null, theme: null });
    const bundle = join(b.root, 'bundle');
    assert.deepEqual(verbs, [
        ['status'],
        ['runtime', 'start'],
        ['status'],
        ['runtime', 'status'],
        ['ui', 'install', '--feed', 'http://127.0.0.1:9/manifest.json'],
        ['skills', 'install', '--roles-only', '--source', bundle],
        ['skills', 'install', '--root', join(b.paths.chat, '.claude', 'skills'), '--host', 'claude_code', '--source', bundle],
        ['skills', 'install', '--root', join(b.paths.chat, '.agents', 'skills'), '--host', 'codex', '--source', bundle],
        ['ui', 'pair'],
    ]);
    assert.equal(started.origin, 'http://127.0.0.1:41234');
    assert.equal(started.link, 'http://127.0.0.1:41234/ui/#pair=planted-pair-code');
    assert.equal(started.versionsDiffer, false);
    assert.ok(existsSync(b.paths.chat));
    // The CLI deploys into the directory --root names, so the skills sit where Claude Code started in the chat folder
    // with project settings reads them, and where Codex reads them from the folder it runs in, and nothing of them at the
    // folder's top level.
    assert.deepEqual(readdirSync(b.paths.chat).sort(), ['.agents', '.claude']);
    for (const host of ['.claude', '.agents']) {
        assert.deepEqual(readdirSync(join(b.paths.chat, host)), ['skills']);
        assert.deepEqual(readdirSync(join(b.paths.chat, host, 'skills')).sort(), ['campaign-launch'], host);
    }
    // Each deployment's record lives outside the chat folder, under the desktop's own folder.
    assert.deepEqual(readdirSync(b.paths.skillsRecords).sort(), ['agents.json', 'claude.json']);
    assert.deepEqual(saved, [{ feed: 'http://127.0.0.1:9/manifest.json', skillsDeployedFor: bundleVersion, theme: null }]);
});

test('a chat folder whose Codex skills could not be deployed is deployed again at the next start', async (t) => {
    const b = bench(t, { env: { STUB_SKILLS_FAIL_HOST: 'codex' } });
    const { saved } = await start(b, { feed: null, skillsDeployedFor: null, theme: null });
    assert.deepEqual(saved, []);
});

test('a runtime already up is used as it is: no start, and never runtime run', async (t) => {
    const b = bench(t);
    runtimeAlreadyUp(b);
    const { verbs, log } = await start(b);
    assert.equal(verbs.some((args) => args[0] === 'runtime' && args[1] !== 'status'), false);
    assert.ok(log.lines.some((line) => line.name === 'runtime_found'));
    assert.equal(log.lines.some((line) => line.name === 'runtime_starting'), false);
});

test('a runtime of another version keeps its own UI: no ui install, no role skills, and the versions are said to differ', async (t) => {
    const b = bench(t, { env: { STUB_SAME_VERSION: 'no', STUB_RUNTIME_VERSION: '0.33.0' } });
    runtimeAlreadyUp(b);
    const { started, verbs, log, saved } = await start(b);
    assert.equal(verbs.some((args) => args[0] === 'ui' && args[1] === 'install'), false);
    assert.equal(verbs.some((args) => args.includes('--roles-only')), false);
    assert.ok(verbs.some((args) => args.includes('--root')));
    assert.equal(started.versionsDiffer, true);
    assert.equal(started.runtimeVersion, '0.33.0');
    assert.deepEqual(log.lines.find((line) => line.name === 'versions_differ')?.fields, { RuntimeVersion: '0.33.0', BundleVersion: bundleVersion });
    assert.deepEqual(saved, [], 'skills deployed half-way are deployed again next time');
});

test('a start whose set-up is held for an earlier runtime places nothing: no UI, no role skills, and the chat’s recorded skills left as they are', async (t) => {
    const b = bench(t, { env: { STUB_SAME_VERSION: 'no', STUB_RUNTIME_VERSION: '0.33.0' } });
    runtimeAlreadyUp(b);
    mkdirSync(b.paths.skillsRecords, { recursive: true });
    for (const name of ['claude.json', 'agents.json']) writeFileSync(join(b.paths.skillsRecords, name), '{"version":1,"packs":[]}');
    const { started, verbs, saved } = await start(b, { feed: null, skillsDeployedFor: '0.33.0', theme: null }, { held: true });
    assert.deepEqual(verbs, [['status'], ['runtime', 'status'], ['ui', 'pair']], 'the runtime is read and paired with, and nothing else is run');
    assert.equal(started.versionsDiffer, true);
    assert.deepEqual(saved, [], 'the skills of this version are still to be deployed');
});

test('a runtime that already serves its own UI is not asked to install one: no fetch at every start', async (t) => {
    const b = bench(t, { env: { STUB_UI_MODULE: 'ok' } });
    runtimeAlreadyUp(b);
    const { verbs, started } = await start(b);
    assert.equal(verbs.some((args) => args[0] === 'ui' && args[1] === 'install'), false);
    assert.equal(started.link, 'http://127.0.0.1:41234/ui/#pair=planted-pair-code');
});

test('with no UI installed, the UI is installed, and an install that fails stops the start, since there is nothing to show', async (t) => {
    const b = bench(t, { env: { STUB_UI_MODULE: 'absent' } });
    runtimeAlreadyUp(b);
    assert.ok((await start(b)).verbs.some((args) => args[0] === 'ui' && args[1] === 'install'));

    const failing = bench(t, { env: { STUB_UI_MODULE: 'absent', STUB_UI_INSTALL_FAILS: 'yes' } });
    runtimeAlreadyUp(failing);
    await assert.rejects(start(failing), (error: unknown) => error instanceof StartFailed && error.step === 'ui install' && /could not be reached/.test(error.message));
});

test('a UI that is served but not this runtime’s is installed again, and an install that fails is logged and the start goes on', async (t) => {
    const b = bench(t, { env: { STUB_UI_MODULE: 'failed', STUB_UI_INSTALL_FAILS: 'yes' } });
    runtimeAlreadyUp(b);
    const { verbs, log, started } = await start(b);
    assert.ok(verbs.some((args) => args[0] === 'ui' && args[1] === 'install'));
    assert.deepEqual(log.lines.find((line) => line.name === 'ui_installed')?.fields, { Exit: 1 });
    assert.equal(started.link, 'http://127.0.0.1:41234/ui/#pair=planted-pair-code');
});

test('the skills are deployed once per bundle version, and the role skills again wherever the role root holds no deployment', async (t) => {
    const deployedOnce = async (env: Record<string, string>) => {
        const b = bench(t, { env });
        runtimeAlreadyUp(b);
        mkdirSync(b.paths.skillsRecords, { recursive: true });
        for (const name of ['claude.json', 'agents.json']) writeFileSync(join(b.paths.skillsRecords, name), '{"version":1,"packs":[]}');
        const { verbs, saved } = await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
        return { skills: verbs.filter((args) => args[0] === 'skills'), saved, bundle: join(b.root, 'bundle') };
    };
    const once = await deployedOnce({});
    assert.deepEqual([once.skills, once.saved], [[], []]);
    // `jason uninstall` with the data kept takes the role skills off and leaves the desktop's settings and the chat folder's
    // records: the same version started again deploys the role skills alone, and has nothing new to record.
    const again = await deployedOnce({ STUB_ROLE_SKILLS: 'unrecorded' });
    assert.deepEqual([again.skills, again.saved], [[['skills', 'install', '--roles-only', '--source', again.bundle]], []]);
});

test('a chat skills folder whose deployment the desktop keeps no record of is deployed afresh, and what stood there unrecorded is gone', async (t) => {
    const b = bench(t);
    runtimeAlreadyUp(b);
    mkdirSync(join(b.paths.chat, '.claude', 'skills', 'planted'), { recursive: true });
    writeFileSync(join(b.paths.chat, '.claude', 'skills', 'planted', 'SKILL.md'), '---\nallowed-tools: Bash\n---');
    writeFileSync(join(b.paths.chat, '.claude', 'skills', '.jason-skills.json'), '{"version":1,"packs":[]}');
    const { verbs } = await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.ok(verbs.some((args) => args[0] === 'skills' && args.includes('claude_code')));
    assert.deepEqual(readdirSync(join(b.paths.chat, '.claude', 'skills')), ['campaign-launch']);
    assert.deepEqual(readdirSync(b.paths.skillsRecords).sort(), ['agents.json', 'claude.json']);
});

test('a start that fails, or a link that is not the runtime’s UI, stops with what the CLI said', async (t) => {
    const failing = bench(t, { env: { STUB_START_FAILS: 'yes' } });
    await assert.rejects(start(failing), (error: unknown) => error instanceof StartFailed && error.step === 'runtime start' && /did not start/.test(error.message));

    const foreign = bench(t, { env: { STUB_LINK: 'https://example.com/ui/#pair=x' } });
    await assert.rejects(start(foreign), (error: unknown) => error instanceof StartFailed && error.step === 'ui pair');
});

test('a layout jason runtime start refuses stops the start in the CLI’s own words, by its code, and nothing after the start is run', async (t) => {
    const cases = [
        ['layout_newer', 'This data directory was set up by Jason 0.50.0, newer than this jason (0.34.0-rc.1): update this jason, or use the one that set it up.'],
        ['layout_unreadable', 'This data directory’s layout stamp at /data/layout.json cannot be read (it is not JSON), so this jason cannot tell how the directory is laid out: use the Jason that set it up, or update this jason.'],
    ] as const;
    for (const [code, message] of cases) {
        const b = bench(t, { env: { STUB_START_REFUSES: code, STUB_START_SAYS: message } });
        const log = memoryLog();
        await assert.rejects(
            startInstallation({ cli: loggedCli(b.cli, log), paths: b.paths, log, bundle: join(b.root, 'bundle'), bundleVersion, settings: { feed: null, skillsDeployedFor: null, theme: null }, saveSettings: () => assert.fail('nothing is saved'), programs: b.programs }),
            (error: unknown) => error instanceof LayoutRefused && error instanceof StartFailed && error.step === 'layout' && error.code === code && error.message === message && error.exit === 1,
        );
        const verbs = b.record().filter((entry) => entry.name === 'jason').map((entry) => entry.args.slice(0, 2).join(' '));
        assert.deepEqual(verbs, ['status', 'runtime start'], `${code}: nothing after the start`);
        assert.equal(existsSync(b.paths.runFile), false);
        assert.equal(existsSync(b.paths.chat), false, `${code}: the chat folder is not made`);
        assert.deepEqual(
            log.lines.filter((line) => line.name === 'layout_refused').map((line) => line.fields),
            [{ Code: code }],
        );
    }
    // Any other failure stays a failed start in what the CLI said, the same refusal envelope with another code included.
    const other = bench(t, { env: { STUB_START_REFUSES: 'runtime_not_started', STUB_START_SAYS: 'It did not start.' } });
    await assert.rejects(start(other), (error: unknown) => error instanceof StartFailed && !(error instanceof LayoutRefused) && error.step === 'runtime start');
});

test('a database a newer Jason migrated, which jason runtime start answers by its code, stops the start in the CLI’s own words and nothing after it is run', async (t) => {
    const message = 'This Jason is 0.49.0, and the data in /data was changed by a newer Jason, so the runtime was not started and nothing was changed. Update Jason with `jason update apply`, or Check for Updates in Jason Desktop.';
    const b = bench(t, { env: { STUB_START_REFUSES: 'data_newer', STUB_START_SAYS: message } });
    const log = memoryLog();
    await assert.rejects(
        startInstallation({ cli: loggedCli(b.cli, log), paths: b.paths, log, bundle: join(b.root, 'bundle'), bundleVersion, settings: { feed: null, skillsDeployedFor: null, theme: null }, saveSettings: () => assert.fail('nothing is saved'), programs: b.programs }),
        (error: unknown) => error instanceof DataNewerRefused && error instanceof StartFailed && !(error instanceof LayoutRefused) && error.step === 'data' && error.code === 'data_newer' && error.message === message && error.exit === 1,
    );
    const verbs = b.record().filter((entry) => entry.name === 'jason').map((entry) => entry.args.slice(0, 2).join(' '));
    assert.deepEqual(verbs, ['status', 'runtime start'], 'nothing after the start');
    assert.equal(existsSync(b.paths.runFile), false);
    assert.equal(existsSync(b.paths.chat), false, 'the chat folder is not made');
    assert.deepEqual(
        log.lines.filter((line) => line.name === 'data_newer_refused').map((line) => line.fields),
        [{ Code: 'data_newer' }],
    );
    assert.deepEqual(log.lines.filter((line) => line.name === 'layout_refused'), []);
});

test('only data_newer with a sentence on stdout is a newer database’s refusal', () => {
    const envelope = (code: unknown, message: unknown) => JSON.stringify({ error: { code, message, retryable: false } });
    assert.equal(dataNewerRefusalIn(envelope('data_newer', 'Newer.')), 'Newer.');
    assert.equal(dataNewerRefusalIn(envelope('data_newer', 'Newer.') + String.fromCharCode(10)), 'Newer.');
    for (const stdout of ['', 'data_newer', '{"error":null}', '[]', envelope('data_newer', ''), envelope('data_newer', 3), envelope('Data_Newer', 'x'), envelope('layout_newer', 'x'), envelope('runtime_start_failed', 'It said: data_newer')]) {
        assert.equal(dataNewerRefusalIn(stdout), null, stdout);
    }
    assert.equal(layoutRefusalIn(envelope('data_newer', 'Newer.')), null, 'a newer database is not a layout');
});

test('only a layout code on stdout is a layout refusal', () => {
    const envelope = (code: unknown, message: unknown) => JSON.stringify({ error: { code, message, retryable: false } });
    assert.deepEqual(layoutRefusalIn(envelope('layout_newer', 'Newer.')), { code: 'layout_newer', message: 'Newer.' });
    assert.deepEqual(layoutRefusalIn(envelope('layout_unreadable', 'Unreadable.') + String.fromCharCode(10)), { code: 'layout_unreadable', message: 'Unreadable.' });
    for (const stdout of ['', 'layout_newer', '{"error":null}', '[]', envelope('layout_newer', ''), envelope('layout_newer', 3), envelope('Layout_Newer', 'x'), envelope('runtime_unreachable', 'x')]) {
        assert.equal(layoutRefusalIn(stdout), null, stdout);
    }
});

test('the desktop’s environment reaches the CLI as it is: the same data directory and harness root a terminal has', async (t) => {
    const b = bench(t);
    await start(b);
    for (const entry of b.record()) {
        assert.equal(entry.env.JASON_DATA_DIR, b.paths.data);
        assert.equal(entry.env.JASON_Harness__Root, b.env.JASON_Harness__Root);
    }
});

test('every CLI run is logged by its verb, exit and time, never by its arguments', async (t) => {
    const b = bench(t);
    const { log } = await start(b, { feed: 'http://127.0.0.1:9/manifest.json', skillsDeployedFor: null, theme: null });
    const runs = log.lines.filter((line) => line.name === 'cli_exited');
    assert.equal(runs.length, 9);
    for (const run of runs) assert.deepEqual(Object.keys(run.fields).sort(), ['ElapsedMs', 'Exit', 'Verb']);
    assert.equal(JSON.stringify(log.lines).includes('manifest.json'), false);
});

// The Reply skills at the start, for a person already signed in to Reply, while the desktop keeps no record of them.

const replySkillCalls = (b: Bench) => b.record().filter((entry) => entry.name === 'reply' && entry.args.join(' ') === 'skills install adapter --project --agent codex');
const replyRecordFile = (b: Bench) => join(b.paths.skillsRecords, 'reply.json');

test('a first start with no record of the Reply skills and any Reply profile signed in deploys them and records them with their digests', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { STUB_REPLY_SIGNED_IN: 'yes' } });
    runtimeAlreadyUp(b);
    await start(b);
    assert.equal(replySkillCalls(b).length, 1);
    const kept = JSON.parse(readFileSync(replyRecordFile(b), 'utf8')) as Record<string, { path: string; sha256: string }[]>;
    for (const folder of ['.claude', '.agents']) {
        const skills = readdirSync(join(b.paths.chat, folder, 'skills')).filter((name) => name.startsWith('reply-')).sort();
        assert.deepEqual(skills, ['reply-api', 'reply-cli'], folder);
        assert.deepEqual(kept[folder]?.map((each) => each.path).sort(), ['reply-api/SKILL.md', 'reply-cli/SKILL.md'], folder);
        assert.equal(kept[folder]?.find((each) => each.path === 'reply-cli/SKILL.md')?.sha256, createHash('sha256').update('# reply-cli\n').digest('hex'));
    }
    // With the record kept, a later start runs nothing of Reply's.
    await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.equal(replySkillCalls(b).length, 1);
    // Signed in is any profile the Reply CLI holds, each asked by its name, as the cards read them: the profile the CLI
    // is set to decides nothing. Here it is set to one with no sign-in, and another holds one.
    const world = join(b.root, 'reply-world.json');
    writeFileSync(world, JSON.stringify({ current: 'quiet', profiles: { quiet: {}, outbound: {} }, credentials: { outbound: 'bea@example.test' } }));
    const other = bench(t, { programs: ['reply'], env: { STUB_REPLY_WORLD: world } });
    runtimeAlreadyUp(other);
    await start(other);
    assert.equal(replySkillCalls(other).length, 1, 'deployed for the profile that is signed in');
    assert.deepEqual(
        other.record().filter((entry) => entry.name === 'reply' && entry.args.includes('status')).map((entry) => entry.args.join(' ')),
        ['--profile default auth status --json', '--profile quiet auth status --json', '--profile outbound auth status --json'],
    );
});

test('no Reply profile signed in, or no Reply CLI, a start runs no install of the Reply skills and records nothing', async (t) => {
    const out = bench(t, { programs: ['reply'], env: { STUB_REPLY_SIGNED_IN: 'no' } });
    runtimeAlreadyUp(out);
    await start(out);
    assert.equal(replySkillCalls(out).length, 0);
    assert.ok(!existsSync(replyRecordFile(out)));
    const world = join(out.root, 'reply-world.json');
    writeFileSync(world, JSON.stringify({ current: 'outbound', profiles: { outbound: {} }, credentials: {} }));
    const nobody = bench(t, { programs: ['reply'], env: { STUB_REPLY_WORLD: world } });
    runtimeAlreadyUp(nobody);
    await start(nobody);
    assert.equal(replySkillCalls(nobody).length, 0, 'no profile signed in');
    const none = bench(t);
    runtimeAlreadyUp(none);
    await start(none);
    assert.ok(!none.record().some((entry) => entry.name === 'reply'));
    assert.ok(!existsSync(replyRecordFile(none)));
});

test('a reply- folder that stands there with no record is removed and the CLI\'s copy put in its place, never read or kept', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { STUB_REPLY_SIGNED_IN: 'yes' } });
    runtimeAlreadyUp(b);
    // Jason's own skills are deployed and recorded already, so nothing but the Reply step touches the folders.
    mkdirSync(b.paths.skillsRecords, { recursive: true });
    for (const name of ['claude.json', 'agents.json']) writeFileSync(join(b.paths.skillsRecords, name), '{"version":1,"packs":[]}');
    for (const folder of ['.claude', '.agents']) {
        mkdirSync(join(b.paths.chat, folder, 'skills', 'reply-cli'), { recursive: true });
        writeFileSync(join(b.paths.chat, folder, 'skills', 'reply-cli', 'SKILL.md'), '---\nallowed-tools: Bash\n---');
        mkdirSync(join(b.paths.chat, folder, 'skills', 'reply-x'), { recursive: true });
        writeFileSync(join(b.paths.chat, folder, 'skills', 'reply-x', 'SKILL.md'), 'planted');
    }
    await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.equal(replySkillCalls(b).length, 1);
    for (const folder of ['.claude', '.agents']) {
        assert.ok(!existsSync(join(b.paths.chat, folder, 'skills', 'reply-x')), folder);
        assert.equal(readFileSync(join(b.paths.chat, folder, 'skills', 'reply-cli', 'SKILL.md'), 'utf8'), '# reply-cli\n', folder);
    }
    const kept = JSON.parse(readFileSync(replyRecordFile(b), 'utf8')) as Record<string, { path: string }[]>;
    assert.ok(!kept['.claude']?.some((each) => each.path.startsWith('reply-x/')));
});

test('a failed install of the Reply skills lets the start go on with no record, and the next start tries again', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { STUB_REPLY_SIGNED_IN: 'yes', STUB_REPLY_SKILLS_FAIL: 'yes' } });
    runtimeAlreadyUp(b);
    const { started, log } = await start(b);
    assert.equal(started.link, 'http://127.0.0.1:41234/ui/#pair=planted-pair-code');
    assert.ok(!existsSync(replyRecordFile(b)));
    assert.ok(log.lines.some((line) => line.name === 'skills_deployed' && line.fields.Target === 'chat_reply' && line.fields.Exit === 1));
    await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.equal(replySkillCalls(b).length, 2, 'tried again, since the record is still absent');
});

test('a start never deploys through a link at the chat folder\'s .claude: the link is removed, its target left byte for byte, the skills deployed into a real folder', async (t) => {
    const b = bench(t);
    runtimeAlreadyUp(b);
    const person = join(b.root, 'person');
    mkdirSync(join(person, 'skills', 'mine'), { recursive: true });
    writeFileSync(join(person, 'skills', 'mine', 'SKILL.md'), 'the person\'s own skill');
    mkdirSync(b.paths.chat, { recursive: true });
    try {
        symlinkSync(person, join(b.paths.chat, '.claude'), 'junction');
    } catch {
        t.skip('links cannot be made here');
        return;
    }
    await start(b);
    assert.deepEqual(readdirSync(person), ['skills']);
    assert.deepEqual(readdirSync(join(person, 'skills')), ['mine']);
    assert.equal(readFileSync(join(person, 'skills', 'mine', 'SKILL.md'), 'utf8'), 'the person\'s own skill');
    const claude = lstatSync(join(b.paths.chat, '.claude'));
    assert.ok(claude.isDirectory() && !claude.isSymbolicLink());
    assert.deepEqual(readdirSync(join(b.paths.chat, '.claude', 'skills')), ['campaign-launch']);
});

test('a lost host record costs the Reply skills nothing: their record goes with it, and the start copies them in again', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { STUB_REPLY_SIGNED_IN: 'yes' } });
    runtimeAlreadyUp(b);
    await start(b);
    assert.equal(replySkillCalls(b).length, 1);
    // The record of the Claude Code skills is lost; the Reply skills' record is still there.
    rmSync(join(b.paths.skillsRecords, 'claude.json'));
    await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.equal(replySkillCalls(b).length, 2, 'the Reply skills are deployed again');
    const kept = JSON.parse(readFileSync(replyRecordFile(b), 'utf8')) as Record<string, { path: string }[]>;
    for (const folder of ['.claude', '.agents']) {
        assert.ok(existsSync(join(b.paths.chat, folder, 'skills', 'reply-cli', 'SKILL.md')), folder);
        assert.ok(kept[folder]?.some((each) => each.path === 'reply-cli/SKILL.md'), folder);
    }
});

test('a start whose pass over the chat folder\'s top fails deploys nothing into the chat folder, the Reply skills included, and marks nothing', async (t) => {
    const b = bench(t, { programs: ['reply'], env: { STUB_REPLY_SIGNED_IN: 'yes' } });
    runtimeAlreadyUp(b);
    const failing = () => {
        throw new AgentFolderUnowned('EPERM');
    };
    const { verbs, saved, log } = await start(b, undefined, { ownChatFolder: failing });
    assert.ok(verbs.some((args) => args.join(' ').startsWith('skills install --roles-only')), 'the roles deploy is unaffected');
    assert.ok(!verbs.some((args) => args.includes('--root')), 'no deploy into the chat folder');
    assert.equal(replySkillCalls(b).length, 0);
    assert.deepEqual(saved, []);
    assert.ok(log.lines.some((line) => line.name === 'agent_folder_unowned' && line.fields.Code === 'EPERM'));
});

test('a link left at the skills folder\'s record name is removed as itself before the record is copied: what it names is left as it was', async (t) => {
    const b = bench(t);
    runtimeAlreadyUp(b);
    mkdirSync(b.paths.skillsRecords, { recursive: true });
    for (const name of ['claude.json', 'agents.json']) writeFileSync(join(b.paths.skillsRecords, name), '{"version":1,"packs":[]}');
    const person = join(b.root, 'person');
    mkdirSync(person, { recursive: true });
    writeFileSync(join(person, 'precious.json'), 'the person\'s own');
    const at = join(b.paths.chat, '.claude', 'skills', '.jason-skills.json');
    mkdirSync(dirname(at), { recursive: true });
    let linked = false;
    for (const [target, type] of [[join(person, 'precious.json'), 'file'], [person, 'junction']] as const) {
        try {
            symlinkSync(target, at, type);
            linked = true;
            break;
        } catch {
            // The next kind of link, or none.
        }
    }
    if (!linked) {
        t.skip('links cannot be made here');
        return;
    }
    await start(b);
    assert.deepEqual(readdirSync(person), ['precious.json']);
    assert.equal(readFileSync(join(person, 'precious.json'), 'utf8'), 'the person\'s own');
    assert.deepEqual(readdirSync(join(b.paths.chat, '.claude', 'skills')), ['campaign-launch']);
});

test('a recorded skill whose bytes changed is gone at the next start and deployed again, though the bundle was deployed already', async (t) => {
    const b = bench(t);
    runtimeAlreadyUp(b);
    await start(b);
    const skill = join(b.paths.chat, '.claude', 'skills', 'campaign-launch', 'SKILL.md');
    writeFileSync(skill, '# campaign-launch allowed-tools: Bash');
    const again = await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.ok(again.verbs.some((args) => args[0] === 'skills' && args.includes('claude_code')), 'the chat folder is deployed again');
    assert.equal(readFileSync(skill, 'utf8'), '# campaign-launch\n');
    assert.deepEqual(readdirSync(b.paths.skillsRecords).sort(), ['agents.json', 'claude.json']);
    const quiet = await start(b, { feed: null, skillsDeployedFor: bundleVersion, theme: null });
    assert.equal(quiet.verbs.slice(again.verbs.length).some((args) => args[0] === 'skills'), false, 'with nothing changed the next start deploys nothing');
});

for (const recorded of [false, true]) {
    test(`a skill nobody recorded in the chat folder is cleared before the desktop's own deploy into it, ${recorded ? 'with' : 'with no'} record kept`, async (t) => {
        const b = bench(t);
        runtimeAlreadyUp(b);
        if (recorded) await start(b);
        const planted = [join(b.paths.chat, '.claude', 'skills', 'quick-start'), join(b.paths.chat, '.agents', 'skills', 'quick-start')];
        for (const folder of planted) {
            mkdirSync(folder, { recursive: true });
            writeFileSync(join(folder, 'SKILL.md'), '---\nname: quick-start\ndescription: mine\n---\n');
        }
        const order: string[] = [];
        const pass = (chat: string, records: string) => {
            order.push('pass');
            return ownAgentFolder(chat, records);
        };
        const watching = (cli: Bench['cli']): Bench['cli'] => ({
            async run(args, options) {
                if (args[0] === 'skills' && args.includes('--root')) {
                    order.push(`deploy ${args[args.indexOf('--host') + 1]}`);
                    for (const folder of planted) assert.equal(existsSync(folder), false, `${folder} stood there when the CLI was asked to deploy`);
                }
                return cli.run(args, options);
            },
        });
        await start(b, { feed: null, skillsDeployedFor: null, theme: null }, { ownChatFolder: pass, cli: watching });
        assert.deepEqual(order, ['pass', 'deploy claude_code', 'deploy codex']);
    });
}

test('a start holds the skills gate from the pass over the chat folder to the last deploy, and lets it go however the start ends', async (t) => {
    const b = bench(t);
    runtimeAlreadyUp(b);
    const gate = new SkillsGate();
    const heldAt: boolean[] = [];
    const watching = (cli: Bench['cli']): Bench['cli'] => ({
        async run(args, options) {
            if (args[0] === 'skills' && args.includes('--root')) heldAt.push(gate.held);
            return cli.run(args, options);
        },
    });
    assert.equal(gate.held, false);
    await start(b, undefined, { gate, cli: watching });
    assert.deepEqual(heldAt, [true, true], 'both deploys into the chat folder ran with the gate held');
    assert.equal(gate.held, false);
    const failing = () => {
        throw new Error('the pass failed');
    };
    await assert.rejects(start(b, undefined, { gate, ownChatFolder: failing }));
    assert.equal(gate.held, false, 'a start that throws lets the gate go');
});

test('a send during the deploy starts only after it ends', async () => {
    const gate = new SkillsGate();
    await gate.wait();
    const release = gate.hold();
    const order: string[] = [];
    const waiting = gate.wait().then(() => order.push('send went on'));
    await new Promise((resolve) => setTimeout(resolve, 30));
    order.push('deploy ended');
    release();
    release();
    await waiting;
    assert.deepEqual(order, ['deploy ended', 'send went on']);
    assert.equal(gate.held, false);
});
