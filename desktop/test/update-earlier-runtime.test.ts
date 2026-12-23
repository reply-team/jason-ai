// A new Jason dragged over the old one on macOS while the old version's runtime runs in the background. The new version's
// plugin packages placed under that runtime are refused by it, and every replaced plugin fails until the runtime is restarted. So the
// first start asks before it places anything: Restart stops that runtime and the set-up goes on with none up; Later
// places nothing, records nothing, and the next start asks again. These rows run the set-up against a stand-in of the
// carried jason that keeps what a machine would: which runtime runs, whose, and which version's packages are in place.

import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import type { Cli, CliResult } from '../src/cli.ts';
import { earlierRuntimeDoor, earlierRuntimeQuestion, earlierRuntimeRefusal, lookAtRuntime, type RestartAnswer } from '../src/update-earlier-runtime.ts';
import { finishArguments, finishingOf, MachineSetup, noLimit, putBackTold, readSetupRecord, runtimeDoor, setupMenuOf } from '../src/machine-setup.ts';
import { wrapperScript, wrapperTarget } from '../src/command-line.ts';
import { ownRuntimeDeps, type OwnRuntimeDeps } from '../src/own-runtime.ts';
import { desktopPaths } from '../src/paths.ts';
import { askBox } from '../src/reply-senders.ts';
import { versionsDifferSentence } from '../src/setup.ts';
import { menuItemOf, packageMovedTo, restartQuestion, runtimeBehind } from '../src/updates.ts';
import { memoryLog } from './harness.ts';

const carried = '/Applications/Jason.app/Contents/Resources/bundle/jason';
const before = '0.52.4';
const after = '0.52.5';

const printed = (body: unknown, exit = 0): CliResult => ({ exit, stdout: `${JSON.stringify(body)}\n`, stderr: '' });
const refused = (code: string, exit = 3): CliResult => printed({ error: { code, message: 'said', retryable: true } }, exit);

const report = { version: after, executable: carried, command: { runs: '/Users/a/.local/bin/jason', placed: true, open_shell: '/Users/a/.local/bin/jason', changed: false, profiles: [], taken_back: [] }, skills: [], runtime: 'not_running', done: [], left: [], problems: [], completed: true };

interface Mac {
    data: string;
    /** The runtime that runs, by its version; null where none does. */
    runtime: string | null;
    /** What it runs as: the carried file unless a row names another. */
    image: string;
    /** Whether it answers; one that does not is a process that is there. */
    answers: boolean;
    /** What `jason runtime stop` comes to: the runtime gone, or a refusal with the runtime left up. */
    stops: boolean;
    /** Whether the CLI could write the note that a start is owed; one it cannot write is said on its standard error alone. */
    notes: boolean;
    /** The version whose plugin packages are in place. */
    packages: string;
    /** Every verb of the carried jason, in order. */
    calls: string[];
    cli: Cli;
}

function mac(t: { after(fn: () => void): void }, over: Partial<Pick<Mac, 'runtime' | 'image' | 'answers' | 'stops' | 'notes' | 'packages'>> = {}): Mac {
    const root = mkdtempSync(join(tmpdir(), 'jason-earlier-runtime-'));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    const data = join(root, '.jason');
    const paths = desktopPaths(data);
    mkdirSync(join(data, 'run'), { recursive: true });
    const machine: Mac = {
        data,
        runtime: before,
        image: carried,
        answers: true,
        stops: true,
        notes: true,
        packages: before,
        calls: [],
        ...over,
        cli: {
            async run(args) {
                const verb = args.join(' ');
                machine.calls.push(verb);
                switch (verb) {
                    case 'runtime status':
                        return machine.runtime !== null && machine.answers ? printed({ instance_id: `rt_${machine.runtime}`, runtime_version: machine.runtime }) : refused(machine.runtime === null ? 'no_descriptor' : 'runtime_unreachable');
                    case 'runtime stop --start-owed':
                        if (!machine.stops) return refused('internal_error', 1);
                        if (machine.notes) writeFileSync(paths.startOwed, '{"stopped_at":"2026-12-22T12:00:00Z"}\n');
                        up(null);
                        return printed({ stopped: true });
                    case 'runtime start':
                        rmSync(paths.startOwed, { force: true });
                        up(after);
                        return printed({ runtime_version: after });
                    case 'install --terminal-path /usr/bin:/bin':
                        return printed(report);
                    case 'update apply --finish':
                        machine.packages = after;
                        return printed({ version: after, installation_found: true, complete: true, parts: [] });
                    default:
                        throw new Error(`The row did not expect jason ${verb}.`);
                }
            },
        },
    };
    const up = (version: string | null) => {
        machine.runtime = version;
        if (version === null) rmSync(paths.runFile, { force: true });
        else writeFileSync(paths.runFile, JSON.stringify({ runtime_version: version, instance_id: `rt_${version}`, pid: 4242, installed_image: machine.image }));
    };
    up(machine.runtime);
    return machine;
}

/** One start of the new version's Desktop on that machine, its question answered as the row says. */
function startOn(machine: Mac, answer: (runtime: string) => Promise<RestartAnswer> | RestartAnswer, version = after) {
    const paths = desktopPaths(machine.data);
    const log = memoryLog();
    const asked: string[] = [];
    const told: string[] = [];
    const own: OwnRuntimeDeps = {
        platform: 'darwin',
        executable: carried,
        runFile: paths.runFile,
        readRunFile: () => (existsSync(paths.runFile) ? readFileSync(paths.runFile, 'utf8') : null),
        cli: machine.cli,
        realpath: (path) => path,
        isRunning: () => machine.runtime !== null,
    };
    const setup = new MachineSetup({
        cli: machine.cli,
        executable: carried,
        version,
        platform: 'darwin',
        offered: true,
        record: paths.machineSetup,
        terminalPath: async () => '/usr/bin:/bin',
        runtime: runtimeDoor(machine.cli, paths.runFile),
        log,
        finishingStep: async () => finishingOf(await machine.cli.run(finishArguments, { timeoutMs: noLimit })),
        startOwed: paths.startOwed,
        earlier: earlierRuntimeDoor(own, version, {
            ask: async (runtime) => {
                asked.push(runtime);
                return answer(runtime);
            },
            refused: (why) => void told.push(why),
        }),
    });
    return { setup, log, asked, told, recorded: () => readSetupRecord(paths.machineSetup).ranFor };
}

const placing = ['install --terminal-path /usr/bin:/bin', 'update apply --finish'];
const placed = (machine: Mac) => machine.calls.filter((call) => placing.includes(call));

test('THE DECISION: only this application’s own runtime, answering and of an earlier version, is asked about; every other start is what it was', async (t) => {
    const rows: { name: string; over: Parameters<typeof mac>[1]; version?: string; asks: boolean }[] = [
        { name: 'an earlier release', over: { runtime: '0.52.4' }, asks: true },
        { name: 'a much earlier one', over: { runtime: '0.49.0' }, asks: true },
        { name: 'a candidate under its final', over: { runtime: '0.52.5-rc.8' }, asks: true },
        { name: 'an earlier candidate under a later one', over: { runtime: '0.52.5-rc.9' }, version: '0.52.5-rc.10', asks: true },
        { name: 'the same version', over: { runtime: '0.52.5' }, asks: false },
        { name: 'the same version, its build named after a plus', over: { runtime: '0.52.5+14315ba2' }, asks: false },
        { name: 'a newer release', over: { runtime: '0.53.0' }, asks: false },
        { name: 'the final over its candidate', over: { runtime: '0.52.5' }, version: '0.52.5-rc.9', asks: false },
        { name: 'none running', over: { runtime: null }, asks: false },
        { name: 'one of this version that does not answer', over: { runtime: '0.52.5', answers: false }, asks: false },
        { name: 'another installation’s that does not answer', over: { image: '/Users/a/.local/bin/jason', answers: false }, asks: false },
        { name: 'another installation’s, from its own file', over: { image: '/Users/a/.local/bin/jason' }, asks: false },
        { name: 'another Jason.app’s', over: { image: '/Users/a/Applications/Jason.app/Contents/Resources/bundle/jason' }, asks: false },
    ];
    for (const row of rows) {
        const machine = mac(t, row.over);
        const start = startOn(machine, () => 'later', row.version);
        await start.setup.atStart();
        assert.deepEqual(start.asked, row.asks ? [machine.runtime] : [], row.name);
        assert.equal(start.setup.held, row.asks, row.name);
        // Where nobody is asked the set-up runs as it always did.
        assert.deepEqual(placed(machine), row.asks ? [] : placing, row.name);
    }
});

test('AN EARLIER RUNTIME OF OURS THAT DOES NOT ANSWER, by its run file, is never set up under: nobody is asked, nothing is placed, and the next start asks once it answers', async (t) => {
    const machine = mac(t, { answers: false });
    const start = startOn(machine, () => 'restart');
    await start.setup.atStart();
    assert.deepEqual(start.asked, []);
    assert.deepEqual(placed(machine), []);
    assert.deepEqual([machine.runtime, machine.packages, start.recorded()], [before, before, null]);
    assert.deepEqual(start.setup.state, { state: 'held', runtime: before }, 'what the item and the notice offer the restart by');
    assert.deepEqual(start.log.lines.find((line) => line.name === 'earlier_runtime_silent')?.fields, { RuntimeVersion: before, BundleVersion: after });
    await start.setup.resume();
    assert.deepEqual(placed(machine), [], 'still silent');
    machine.answers = true;
    const next = startOn(machine, () => 'restart');
    await next.setup.atStart();
    assert.deepEqual(next.asked, [before]);
    assert.deepEqual([machine.runtime, machine.packages, next.recorded()], [after, after, after]);
});

test('RESTART: the earlier runtime is stopped before anything is placed, the set-up runs with none up, and the new version’s is started', async (t) => {
    const machine = mac(t);
    const start = startOn(machine, () => 'restart');
    await start.setup.atStart();
    const stop = machine.calls.indexOf('runtime stop --start-owed');
    assert.ok(stop > 0 && stop < machine.calls.indexOf(placing[0]!), machine.calls.join('\n'));
    assert.deepEqual(placed(machine), placing);
    assert.ok(machine.calls.indexOf('runtime start') > machine.calls.indexOf(placing[1]!), 'started once the packages are in place');
    assert.equal(machine.runtime, after);
    assert.equal(machine.packages, after);
    assert.equal(start.recorded(), after);
    assert.equal(start.setup.held, false);
    assert.equal(start.setup.state.state, 'reported');
    assert.deepEqual(start.log.lines.find((line) => line.name === 'earlier_runtime_asked')?.fields, { RuntimeVersion: before, BundleVersion: after, Answer: 'restart' });
    assert.deepEqual(start.told, []);
    // The Command Line item says whose word the stop was.
    assert.ok(setupMenuOf(start.setup.state, carried).lines.includes('The runtime of the earlier version was stopped, as you asked; Jason Desktop started one again from its own jason.'), setupMenuOf(start.setup.state, carried).lines.join('\n'));
});

test('RESTART starts a runtime even where the CLI could write no note of it, whether the set-up was due or already recorded', async (t) => {
    for (const recorded of [false, true]) {
        const machine = mac(t, recorded ? { runtime: null } : {});
        if (recorded) {
            await startOn(machine, () => 'later').setup.atStart();
            machine.runtime = before;
            writeFileSync(desktopPaths(machine.data).runFile, JSON.stringify({ runtime_version: before, instance_id: `rt_${before}`, pid: 4242, installed_image: carried }));
            machine.calls.length = 0;
        }
        machine.notes = false;
        await startOn(machine, () => 'restart').setup.atStart();
        assert.equal(existsSync(desktopPaths(machine.data).startOwed), false);
        assert.equal(machine.runtime, after, recorded ? 'recorded' : 'due');
        assert.equal(machine.calls.filter((call) => call === 'runtime start').length, 1);
    }
});

test('LATER: nothing is placed, stopped, started or recorded, by the start or by Put Back, and the next start asks again', async (t) => {
    const machine = mac(t);
    const first = startOn(machine, () => 'later');
    await first.setup.atStart();
    // Live's own later moments, and a press of the item's act a menu drawn earlier still holds.
    await first.setup.afterLive();
    await first.setup.putBack();
    assert.deepEqual([...new Set(machine.calls)], ['runtime status'], 'the look alone');
    assert.equal(machine.runtime, before);
    assert.equal(machine.packages, before);
    assert.equal(first.recorded(), null);
    assert.equal(existsSync(desktopPaths(machine.data).startOwed), false);
    assert.equal(first.setup.held, true);
    // The Command Line item says what the set-up waits for, and offers nothing that would place the packages.
    const menu = setupMenuOf(first.setup.state, carried);
    assert.deepEqual(menu.acts, []);
    assert.ok(menu.lines.includes(`The set-up of this version waits: Jason’s runtime is still ${before}. Restarting it runs the set-up.`), menu.lines.join('\n'));
    assert.match(putBackTold(first.setup.state).detail, /waits: Jason’s runtime is still 0\.52\.4/);
    // Two openings: asked again, and Restart then does all of it.
    const second = startOn(machine, () => 'restart');
    await second.setup.atStart();
    assert.deepEqual(second.asked, [before]);
    assert.equal(machine.runtime, after);
    assert.equal(machine.packages, after);
    assert.equal(second.recorded(), after);
    // And a third asks nothing.
    const third = startOn(machine, () => 'later');
    await third.setup.atStart();
    assert.deepEqual(third.asked, []);
});

test('a question no window showed, or that failed, is Later', async (t) => {
    for (const answer of [() => 'unshown' as const, () => Promise.reject(new Error('the window is gone'))]) {
        const machine = mac(t);
        const start = startOn(machine, answer);
        await start.setup.atStart();
        assert.equal(start.setup.held, true);
        assert.deepEqual([...new Set(machine.calls)], ['runtime status']);
        assert.equal(start.recorded(), null);
    }
});

test('THE WINDOW CLOSED with the question open is Later: the box ends with it, whatever it then answers, and nothing is placed', async (t) => {
    // The box as main asks it (`askOver`, whose listeners are `boxEnds`'): over the window, ended by the window's close.
    const machine = mac(t);
    let close: () => void = () => undefined;
    const start = startOn(machine, async (runtime) => {
        const yes = await askBox(
            'the window',
            (_window, box: ReturnType<typeof earlierRuntimeQuestion>, signal) =>
                new Promise((resolve) => {
                    assert.deepEqual(box.buttons, ['Restart', 'Later']);
                    signal.addEventListener('abort', () => resolve({ response: 0 }));
                }),
            earlierRuntimeQuestion(runtime, after),
            (_window, abort) => ((close = abort), () => undefined),
        );
        return yes ? 'restart' : 'later';
    });
    const run = start.setup.atStart();
    while (start.setup.state.state !== 'asking' || start.asked.length === 0) await new Promise((resolve) => setTimeout(resolve, 1));
    close();
    await run;
    assert.equal(start.setup.held, true);
    assert.deepEqual([...new Set(machine.calls)], ['runtime status']);
    assert.equal(machine.runtime, before);
    assert.equal(start.recorded(), null);
});

test('A FAILED STOP leaves everything as it was and says so: nothing placed, no record, and the next start asks again', async (t) => {
    const machine = mac(t, { stops: false });
    const start = startOn(machine, () => 'restart');
    await start.setup.atStart();
    assert.deepEqual(placed(machine), []);
    assert.equal(machine.runtime, before);
    assert.equal(machine.packages, before);
    assert.equal(start.recorded(), null);
    assert.equal(start.setup.held, true);
    assert.equal(start.told.length, 1);
    assert.equal(start.told[0], earlierRuntimeRefusal({ kind: 'failed', exit: 1 }));
    assert.equal(
        start.told[0],
        'Jason’s runtime was not restarted, because it did not stop (jason runtime stop exited 1). Nothing of the update was set up, and Jason was left as it was. Stop the runtime with jason runtime stop, then open Jason again.',
    );
    machine.stops = true;
    const next = startOn(machine, () => 'restart');
    await next.setup.atStart();
    assert.deepEqual(next.asked, [before]);
    assert.equal(machine.runtime, after);
});

test('a runtime that stops answering while the question is open is not placed under, and the person is told what to look at', async (t) => {
    const machine = mac(t);
    const start = startOn(machine, () => {
        machine.answers = false;
        return 'restart';
    });
    await start.setup.atStart();
    assert.deepEqual(placed(machine), []);
    assert.equal(machine.runtime, before);
    assert.equal(start.setup.held, true);
    assert.match(start.told[0] ?? '', /^Jason’s runtime was not restarted, because a runtime may be running that did not answer: its run file names process 4242, which is running\. Nothing of the update was set up/);
});

test('a runtime restarted by hand while the question is open is not stopped again: its work goes on, and the set-up runs', async (t) => {
    const machine = mac(t);
    const start = startOn(machine, async (): Promise<RestartAnswer> => {
        await machine.cli.run(['runtime', 'start']);
        return 'restart';
    });
    await start.setup.atStart();
    assert.equal(machine.calls.some((call) => call.startsWith('runtime stop')), false);
    assert.deepEqual(placed(machine), placing);
    assert.equal(start.recorded(), after);
});

test('THE BOX OPEN while the runtime is stopped from a terminal: Restart stops nothing more, sets the version up and starts a runtime; Later places nothing, and the next start is whole', async (t) => {
    for (const answer of ['restart', 'later'] as const) {
        const machine = mac(t);
        const start = startOn(machine, () => {
            // `jason runtime stop` typed by hand: the runtime gone, and no note, since a person's own stop owes no start.
            machine.runtime = null;
            rmSync(desktopPaths(machine.data).runFile);
            return answer;
        });
        await start.setup.atStart();
        assert.equal(machine.calls.some((call) => call.startsWith('runtime stop')), false, answer);
        if (answer === 'restart') {
            assert.deepEqual(placed(machine), placing);
            assert.equal(machine.runtime, after, 'they asked for a restart, so a runtime runs, in the Demo too');
            assert.equal(start.recorded(), after);
            continue;
        }
        assert.deepEqual(placed(machine), []);
        assert.equal(start.recorded(), null);
        // Live brings up a runtime of its own from the new file, on the earlier packages, which it takes; the held set-up
        // then runs in the same window, as main's `resumeSetup` asks.
        await machine.cli.run(['runtime', 'start']);
        await start.setup.resume();
        assert.deepEqual(placed(machine), placing);
        assert.equal(machine.packages, after);
        assert.equal(start.recorded(), after);
    }
});

test('LATER, then the old runtime ends by itself or with the computer: the next start asks nothing and ends whole, whether the login start has brought a runtime up or not', async (t) => {
    for (const atLogin of [true, false]) {
        const machine = mac(t);
        const first = startOn(machine, () => 'later');
        await first.setup.atStart();
        assert.equal(machine.packages, before);
        // It ends with no word of anybody's: no note. At a login the registration starts the file that is there, the new
        // version's, on the earlier version's packages, which a newer runtime takes.
        machine.runtime = null;
        rmSync(desktopPaths(machine.data).runFile);
        if (atLogin) await machine.cli.run(['runtime', 'start']);
        machine.calls.length = 0;
        const next = startOn(machine, () => 'later');
        await next.setup.atStart();
        assert.deepEqual(next.asked, [], 'nothing of the earlier version runs');
        assert.deepEqual(placed(machine), placing);
        assert.equal(machine.packages, after);
        assert.equal(next.recorded(), after);
        assert.equal(next.setup.held, false);
        // Up already, it is told to load the new packages by the finishing step; down, Live starts one, as at any start.
        assert.equal(machine.runtime, atLogin ? after : null);
        assert.equal(machine.calls.some((call) => call.startsWith('runtime st') && call !== 'runtime status'), false);
    }
});

test('OURS however it was started from this application’s file, with that file since replaced: by the Desktop, by the login item, and in a terminal through the wrapper or a link on the PATH', async (t) => {
    const root = realpathSync.native(mkdtempSync(join(tmpdir(), 'jason-earlier-ours-')));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    const bundle = join(root, 'Jason.app', 'Contents', 'Resources', 'bundle');
    const jason = join(bundle, 'jason');
    const runFile = join(root, 'runtime.json');
    mkdirSync(bundle, { recursive: true });
    writeFileSync(jason, 'the earlier version');
    // A terminal finds the application's wrapper, a script that runs the carried file in its own place, so the runtime
    // started through it names that file as every other does.
    const wrapped = wrapperTarget(wrapperScript(jason, null))?.executable;
    assert.equal(wrapped, jason);
    const linked = join(root, 'linked');
    symlinkSync(bundle, linked, 'junction');
    const started: [string, string][] = [
        ['by the Desktop, `jason runtime start` of the carried file', jason],
        ['by the login item, which names the carried file', jason],
        ['by `jason runtime restart` in a terminal, through the wrapper on the PATH', wrapped ?? ''],
        ['by a terminal through a link to the carried file', join(linked, 'jason')],
    ];
    // Dragged over: the whole bundle is another folder now, and the file the runtime's process runs is gone.
    renameSync(join(root, 'Jason.app'), join(root, 'the old one'));
    mkdirSync(bundle, { recursive: true });
    writeFileSync(jason, 'the new version');
    rmSync(join(root, 'the old one'), { recursive: true });
    const cli: Cli = { run: async () => printed({ instance_id: 'rt_A', runtime_version: before }) };
    for (const [how, image] of started) {
        writeFileSync(runFile, JSON.stringify({ runtime_version: before, instance_id: 'rt_A', pid: process.pid, installed_image: image }));
        assert.deepEqual(await lookAtRuntime(ownRuntimeDeps(process.platform, jason, runFile, cli), after), { kind: 'earlier', runtime: before }, how);
    }
    // One from another file is another's, though older, and is not asked about.
    const other = join(root, 'own-folder', 'jason');
    mkdirSync(join(root, 'own-folder'));
    writeFileSync(other, 'a command-line install in a folder of its own');
    writeFileSync(runFile, JSON.stringify({ runtime_version: before, instance_id: 'rt_A', pid: process.pid, installed_image: other }));
    assert.deepEqual(await lookAtRuntime(ownRuntimeDeps(process.platform, jason, runFile, cli), after), { kind: 'clear' });
});

test('A CRASH between the stop and the finish: the next start asks nothing, sets the version up and starts the runtime the note says is owed', async (t) => {
    const machine = mac(t);
    // The stop was made and the Desktop ended there: no runtime, the note standing, the packages still the earlier ones.
    await machine.cli.run(['runtime', 'stop', '--start-owed']);
    machine.calls.length = 0;
    const next = startOn(machine, () => 'later');
    await next.setup.atStart();
    assert.deepEqual(next.asked, []);
    assert.deepEqual(placed(machine), placing);
    assert.equal(machine.runtime, after, 'the owed start is paid, in the Demo as in Live');
    assert.equal(next.recorded(), after);
});

test('a Mac an earlier candidate already set up under the old runtime is asked too: Restart stops and starts, and sets nothing up twice', async (t) => {
    const machine = mac(t, { runtime: null });
    await startOn(machine, () => 'later').setup.atStart();
    assert.equal(machine.packages, after);
    // The runtime of the earlier version is the one running, under packages it refuses.
    machine.runtime = before;
    writeFileSync(desktopPaths(machine.data).runFile, JSON.stringify({ runtime_version: before, instance_id: `rt_${before}`, pid: 4242, installed_image: carried }));
    machine.calls.length = 0;
    const start = startOn(machine, () => 'restart');
    await start.setup.atStart();
    assert.deepEqual(start.asked, [before]);
    assert.deepEqual(placed(machine), []);
    assert.equal(machine.runtime, after);
    assert.equal(start.setup.state.state, 'reported', 'the item shows the set-up’s report again');
});

test('the window waits for a person’s answer without a bound, and for the set-up after it for the bound; one start asks once', async (t) => {
    const machine = mac(t);
    let answer: (said: RestartAnswer) => void = () => undefined;
    const start = startOn(machine, () => new Promise<RestartAnswer>((resolve) => (answer = resolve)));
    const run = start.setup.atStart();
    let asked: 'ended' | 'running' | null = null;
    let settled: 'ended' | 'running' | null = null;
    void start.setup.askedWithin(20).then((how) => (asked = how));
    void start.setup.settledWithin(20).then((how) => (settled = how));
    await new Promise((resolve) => setTimeout(resolve, 120));
    assert.deepEqual([asked, settled], [null, null], 'the bound has passed six times, and the question is open');
    assert.equal(start.setup.state.state, 'asking');
    assert.deepEqual(setupMenuOf(start.setup.state, carried).acts, []);
    // A second start of the application hands itself to this one: the same run, the one question.
    void start.setup.atStart();
    answer('restart');
    await run;
    await new Promise((resolve) => setTimeout(resolve, 40));
    assert.deepEqual([asked, settled], ['ended', 'ended']);
    assert.deepEqual(start.asked, [before]);
});

test('HELD, then `jason runtime restart` in a terminal: the set-up runs in the open window once the runtime is this version’s, and not before', async (t) => {
    const machine = mac(t);
    const start = startOn(machine, () => 'later');
    await start.setup.atStart();
    await start.setup.resume();
    assert.deepEqual(placed(machine), [], 'the runtime is still the earlier one');
    machine.answers = false;
    assert.equal(await start.setup.resume(), false);
    assert.deepEqual(placed(machine), [], 'one that does not answer may still be the earlier one');
    machine.answers = true;
    await machine.cli.run(['runtime', 'start']);
    assert.deepEqual(await Promise.all([start.setup.resume(), start.setup.resume()]), [true, false], 'the page it replaced is loaded anew once');
    assert.deepEqual(placed(machine), placing, 'once');
    assert.equal(start.recorded(), after);
    assert.equal(start.setup.held, false);
    assert.equal(await start.setup.resume(), false);
    assert.deepEqual(placed(machine), placing, 'a set-up that is not held runs nothing');
});

test('the question is short: what runs, what Restart does and what becomes of work in progress, and its default ends nothing', () => {
    const question = earlierRuntimeQuestion(`${before}+14315ba2`, after);
    assert.equal(question.message, 'Restart Jason’s runtime to finish the update to Jason 0.52.5?');
    assert.equal(
        question.detail,
        'Jason’s runtime is still 0.52.4. Restart stops it and starts it again as 0.52.5; work in progress goes on, is tried again or waits for you.',
    );
    assert.deepEqual(question.buttons, ['Restart', 'Later']);
    assert.deepEqual([question.defaultId, question.cancelId], [1, 1]);
});

test('after Later the update item is the deb’s restart, before the updater’s own steps, and the foot of Connect names it', () => {
    assert.equal(runtimeBehind(after, { version: before, ours: true }), after);
    assert.equal(runtimeBehind(after, { version: '0.52.5-rc.8', ours: true }), after);
    for (const runtime of [{ version: before, ours: false }, { version: after, ours: true }, { version: '0.53.0', ours: true }, { version: null, ours: true }]) assert.equal(runtimeBehind(after, runtime), null, JSON.stringify(runtime));
    assert.equal(runtimeBehind(null, { version: before, ours: true }), null);
    // The deb's own rule is this one, and nothing but the deb is moved by a package.
    assert.equal(packageMovedTo({ form: 'deb' }, after, after, { version: before, ours: true }), after);
    assert.equal(packageMovedTo(null, after, after, { version: before, ours: true }), null);
    const item = { label: 'Restart Jason and Its Runtime to Finish the Update to 0.52.5', enabled: true, act: 'restart' };
    assert.deepEqual(menuItemOf({ step: 'idle' }, true, true, after), item);
    assert.deepEqual(menuItemOf({ step: 'offered', version: '0.52.6' }, true, true, after), item, 'one step at a time: this update is finished first');
    // The key's question says whose hand installed the version.
    assert.equal(restartQuestion(after, 'darwin').detail, 'Jason and its runtime start again on the version you installed. That ends a running turn; other work in progress goes on, is tried again or waits for you.');
    assert.match(restartQuestion(after, 'linux').detail, /and Jason starts again on the version your system installed\.$/);
    const foot = versionsDifferSentence(before, after, true, 'Cmd+Shift+D', false, true) ?? '';
    assert.match(foot, /^The runtime is 0\.52\.4 and this desktop carries 0\.52\.5,/);
    assert.match(foot, /Choose Restart Jason and Its Runtime to Finish the Update to 0\.52\.5 in the desktop's Jason menu, or in the menu of its icon in the tray, or run `jason runtime restart`, to bring them to one version\.$/);
    assert.doesNotMatch(foot, /Check for Updates/);
    // A runtime newer than this Mac's desktop, and another installation's, keep the words they had.
    assert.match(versionsDifferSentence('0.53.0', after, true, 'Cmd+Shift+D', false, true) ?? '', /Choose Check for Updates…/);
    assert.match(versionsDifferSentence(before, after, false, 'Cmd+Shift+D', false, true) ?? '', /Run `jason update`/);
});

test('main asks on macOS alone, in an installed build, on the window it shows, and the held set-up runs once the runtime is this version’s', () => {
    const main = readFileSync(new URL('../src/main.ts', import.meta.url), 'utf8');
    const factory = main.slice(main.indexOf('function makeMachineSetup('), main.indexOf('\n}\n', main.indexOf('function makeMachineSetup(')));
    assert.ok(factory.includes("...(process.platform === 'darwin' ? { earlier: earlierRuntimeDoor(ownRuntimeDeps(process.platform, executable, desktopPaths(runOn.person).runFile, cli), bundleVersion(bundle), { ask: askRestart, refused: (why) => dialog.showErrorBox(windowTitle, why) }) } : {}),"), factory);
    // The one stop of the window's that leaves the note of an owed start is this one, made inside the door.
    assert.equal(main.includes('startOwed: true'), false);
    const ask = main.slice(main.indexOf('async function askRestart('), main.indexOf('\n}\n', main.indexOf('async function askRestart(')));
    assert.ok(ask.includes('const window = await startWindow;'), ask);
    assert.ok(ask.includes("if (window.isDestroyed() || !window.isVisible()) return 'unshown';"), 'a start at login asks nobody');
    assert.ok(ask.includes("restartAsked = true;\n    return (await askOver(window, earlierRuntimeQuestion(runtime, version))) ? 'restart' : 'later';"), 'asked over the window, so no notice says it again');
    // What ends a box is one rule (`boxEnds`), the Reply cards' boxes and this one alike.
    const over = main.slice(main.indexOf('function askOver<'), main.indexOf('\n}\n', main.indexOf('function askOver<')));
    assert.ok(over.includes('box, boxEnds(process.platform));'), over);
    assert.equal(main.includes("once('hide'"), false);
    // Both runs hand the window over, once there is something on it to ask over.
    const run = main.slice(main.indexOf('async function run('), main.indexOf('async function runDemo('));
    const demo = main.slice(main.indexOf('async function runDemo('), main.indexOf('function keepElectronUnderData('));
    assert.ok(run.indexOf('windowUp(window);') > run.indexOf("await showStarting(window, 'Starting Jason…', false);"));
    assert.ok(demo.indexOf('windowUp(window);') > demo.indexOf('views = await openDemo('));
    // Live waits for the answer before it says what the set-up does, and before it brings anything up.
    const asked = run.indexOf('await machineSetup?.askedWithin(liveWaitMs);');
    assert.ok(asked > 0 && asked < run.indexOf("if (machineSetup?.state.state === 'running') await showStarting(window, settingUpSentence, false);"));
    // Held, the item offers the restart from here on, the start failed or not; held with nobody asked, a notice says it now.
    const taken = "const held = machineSetup?.state;\n        if (held?.state === 'held') {\n            [runtimeVersion, runtimeIsOurs] = [held.runtime, true];\n            offerPackageRestart();\n        }";
    assert.ok(run.indexOf(taken) > asked && run.indexOf(taken) < run.indexOf('const started = await startPastUpdate('), run);
    // What a held start leaves alone.
    assert.ok(run.includes('held: machineSetup?.held === true,'));
    assert.ok(run.includes('update: async () => (machineSetup?.held === true ? setup.endStartCheck() : setup.updateReplyAtStart()),'));
    assert.ok(run.includes('packagesHeld: () => (onMac ? packageMoved() : null),'));
    // The held set-up goes on where the window pairs with a runtime started anew, where the start itself found this
    // version's, and at a press that finds the restart no longer owed.
    assert.ok(run.includes('if (restarts) void readRuntimeAgain().catch(() => undefined).then(resumeSetup);'));
    assert.equal(run.split('resumeSetup();').length - 1, 2);
    // Run, it replaced the page on disk under a window that had loaded the old one: loaded anew, from the window's own page,
    // since the pairing link differs from the open page after its # alone. At a start only once the window has loaded.
    assert.ok(run.includes('if (packageMoved() !== null) return;\n        void machineSetup?.resume().then((ran) => (ran ? repairer.loadAnew() : undefined));'));
    assert.ok(run.includes('leave: async () => void (current === null ? undefined : await showStarting(current, newPageSentence, false)),'));
    assert.ok(run.indexOf('            resumeSetup();\n') > run.indexOf('            begin();\n        } catch') - 400 && run.indexOf('            resumeSetup();\n') > run.indexOf("log.info('window_loaded'"));
});
