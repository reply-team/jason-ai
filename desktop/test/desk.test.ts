// The tray, its count and its notifications, and the menu's keys: what the desktop's main process does around the
// window, with the CLI and the window stood in for.

import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';
import type { Cli, CliResult } from '../src/cli.ts';
import { AttentionWatcher, attentionCadenceMs, notice, notifiesItself, readAttention, trayView, type Attention } from '../src/attention.ts';
import { fileLogger } from '../src/log.ts';
import { memoryLog } from './harness.ts';
import { acceleratorPattern, bindings, bindingsFor, desktopCommands, isDesktopCommand, itemKeys, keyWords, mayCommand, type DesktopCommand } from '../src/keybindings.ts';
import type { DesktopCommand as PageCommand } from '../../ui/src/platform/desktop.d.ts';
import { actShown, pressAsks, updateAnswerOf, updateStepOf } from '../src/update-item.ts';
import { menuItemOf, pressItem, type UpdateState } from '../src/updates.ts';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const fixtures = join(root, '..', 'docs', 'api', 'fixtures');

/** The response a recorded exchange holds, as the CLI prints it: compact JSON on one line. */
function recorded(operation: string, name: string): string {
    const exchange = JSON.parse(readFileSync(join(fixtures, operation, `${name}.json`), 'utf8')) as { response: unknown };
    return JSON.stringify(exchange.response);
}

/** A CLI that answers each verb from a table and records what it was asked. */
function fakeCli(answer: (args: readonly string[]) => CliResult): Cli & { asked: string[][] } {
    const asked: string[][] = [];
    return {
        asked,
        async run(args) {
            asked.push([...args]);
            return answer(args);
        },
    };
}

const ok = (stdout: string): CliResult => ({ exit: 0, stdout, stderr: '' });
const page = (ids: string[], cursor: string | null = null) => ok(JSON.stringify({ items: ids.map((id) => ({ id, campaign_name: 'Planted Campaign', contact_name: 'Planted Person' })), next_cursor: cursor }));

// ---- The count ----------------------------------------------------------------------------------------------------

test('the count is read through jason approval list and jason decision list, pending only, as the CLI prints them', async () => {
    const cli = fakeCli((args) => ok(recorded(args[0] === 'approval' ? 'approval.list' : 'decision.list', 'pending')));
    const attention = await readAttention(cli);
    const approvals = (JSON.parse(recorded('approval.list', 'pending')) as { items: unknown[] }).items.length;
    const questions = (JSON.parse(recorded('decision.list', 'pending')) as { items: unknown[] }).items.length;
    assert.deepEqual(attention, { state: 'up', approvals, questions });
    assert.deepEqual(cli.asked, [
        ['approval', 'list', '--status', 'pending', '--limit', '1000'],
        ['decision', 'list', '--status', 'pending', '--limit', '1000'],
    ]);
});

test('every page is counted by its cursor, and the reading stops at ten pages', async () => {
    const cli = fakeCli((args) => {
        const cursor = args[args.indexOf('--cursor') + 1];
        if (!args.includes('--cursor')) return page(['a', 'b'], 'c1');
        return cursor === 'c1' ? page(['c'], 'c2') : page(['d']);
    });
    assert.deepEqual(await readAttention(cli), { state: 'up', approvals: 4, questions: 4 });
    assert.deepEqual(cli.asked.slice(0, 3), [
        ['approval', 'list', '--status', 'pending', '--limit', '1000'],
        ['approval', 'list', '--status', 'pending', '--limit', '1000', '--cursor', 'c1'],
        ['approval', 'list', '--status', 'pending', '--limit', '1000', '--cursor', 'c2'],
    ]);

    const endless = fakeCli(() => page(['x'], 'again'));
    assert.deepEqual(await readAttention(endless), { state: 'up', approvals: 10, questions: 10 });
    assert.equal(endless.asked.length, 20);
});

test('a runtime that does not answer, or an answer that is not a list, is the unreachable state, never a count', async () => {
    assert.deepEqual(await readAttention(fakeCli(() => ({ exit: 3, stdout: '', stderr: 'No runtime answered.' }))), { state: 'unreachable' });
    assert.deepEqual(await readAttention(fakeCli(() => ok('{"items":"no"}'))), { state: 'unreachable' });
    assert.deepEqual(await readAttention(fakeCli((args) => (args[0] === 'decision' ? ok('not json') : page([])))), { state: 'unreachable' });
});

test('the tray says what waits, or that the runtime is not answering, by counts alone', () => {
    assert.deepEqual(trayView({ state: 'up', approvals: 0, questions: 0 }), { title: '', tooltip: 'Jason AI Harness: nothing waits on you', status: 'Nothing waits on you' });
    assert.deepEqual(trayView({ state: 'up', approvals: 2, questions: 1 }), { title: '3', tooltip: 'Jason AI Harness: 2 approvals and 1 question wait on you', status: '2 approvals and 1 question wait on you' });
    assert.deepEqual(trayView({ state: 'up', approvals: 1, questions: 0 }), { title: '1', tooltip: 'Jason AI Harness: 1 approval waits on you', status: '1 approval waits on you' });
    assert.deepEqual(trayView({ state: 'unreachable' }), { title: '!', tooltip: 'Jason AI Harness: the runtime is not answering', status: 'The runtime is not answering' });
    assert.deepEqual(trayView({ state: 'reading' }), { title: '', tooltip: 'Jason AI Harness', status: 'Reading what waits on you…' });
    // The Demo reads nothing: it is the sample, and the tray says so.
    assert.deepEqual(trayView({ state: 'demo' }), { title: '', tooltip: 'Jason AI Harness: the demo', status: 'The demo: sample data, nothing is sent' });
});

test('a notification carries counts only, never a campaign’s name, a person’s name or a question’s text', () => {
    assert.deepEqual(notice({ approvals: 1, questions: 0 }), { title: 'Jason needs you', body: '1 approval waits on you.' });
    assert.deepEqual(notice({ approvals: 0, questions: 3 }), { title: 'Jason needs you', body: '3 questions wait on you.' });
    assert.deepEqual(notice({ approvals: 2, questions: 2 }), { title: 'Jason needs you', body: '2 approvals and 2 questions wait on you.' });
});

/** Timers by hand: a scheduled tick runs when the test says so. */
function handTimers() {
    const pending: { run: () => void; ms: number }[] = [];
    return {
        pending,
        setTimeout: (run: () => void, ms: number) => {
            const entry = { run, ms };
            pending.push(entry);
            return entry;
        },
        clearTimeout: (entry: unknown) => {
            const at = pending.indexOf(entry as { run: () => void; ms: number });
            if (at >= 0) pending.splice(at, 1);
        },
        async fire() {
            const next = pending.shift();
            assert.ok(next, 'a tick was scheduled');
            next.run();
            await new Promise((resolve) => setImmediate(resolve));
            await new Promise((resolve) => setImmediate(resolve));
        },
    };
}

test('a rise in what waits is notified with its counts; the first reading, a fall and a level count are not', async () => {
    let approvals: string[] = ['a'];
    let questions: string[] = [];
    let down = false;
    const cli = fakeCli((args) => (down ? { exit: 3, stdout: '', stderr: '' } : page(args[0] === 'approval' ? approvals : questions)));
    const timers = handTimers();
    const shown: Attention[] = [];
    const notified: string[] = [];
    const watcher = new AttentionWatcher({ cli, log: memoryLog(), timers, show: (attention) => shown.push(attention), notify: (text) => notified.push(text.body) });

    watcher.start();
    await timers.fire();
    assert.deepEqual(notified, [], 'what already waits when the desktop starts is no news');
    approvals = ['a', 'b'];
    await timers.fire();
    questions = ['q'];
    await timers.fire();
    approvals = ['a'];
    await timers.fire();
    await timers.fire();
    down = true;
    await timers.fire();
    down = false;
    await timers.fire();
    assert.deepEqual(notified, ['2 approvals wait on you.', '2 approvals and 1 question wait on you.'], 'a reading after the runtime came back is compared with the last count');
    assert.deepEqual(shown.map((attention) => attention.state), ['reading', 'up', 'up', 'up', 'up', 'unreachable', 'up']);
    assert.equal(timers.pending.length, 1);
    assert.ok(timers.pending.every((entry) => entry.ms >= 30_000), 'the cadence is not under 30 seconds');
    assert.ok(attentionCadenceMs >= 30_000);
    watcher.stop();
    assert.equal(timers.pending.length, 0);
});

test('on Windows and Linux the runtime\'s notification is the one per item, so a rise is counted on the tray and notified only on macOS', async () => {
    assert.equal(notifiesItself('darwin'), true);
    assert.equal(notifiesItself('win32'), false, 'the runtime\'s toast opens the desktop on the item there');
    assert.equal(notifiesItself('linux'), false, 'the runtime\'s notification opens the desktop on the item there');

    let approvals: string[] = ['a'];
    const cli = fakeCli((args) => page(args[0] === 'approval' ? approvals : []));
    const timers = handTimers();
    const shown: Attention[] = [];
    const log = memoryLog();
    const watcher = new AttentionWatcher({ cli, log, timers, show: (attention) => shown.push(attention), notify: null });
    watcher.start();
    await timers.fire();
    approvals = ['a', 'b'];
    await timers.fire();
    watcher.stop();
    assert.deepEqual(shown.at(-1), { state: 'up', approvals: 2, questions: 0 }, 'the tray still counts');
    assert.equal(log.lines.some((line) => line.name === 'attention_notified'), false, 'nothing said it notified');
});

test('the count is shown again only when it changed, and a stopped watcher reads nothing more', async () => {
    const cli = fakeCli(() => page(['a']));
    const timers = handTimers();
    const shown: Attention[] = [];
    const watcher = new AttentionWatcher({ cli, log: memoryLog(), timers, show: (attention) => shown.push(attention), notify: () => undefined });
    watcher.start();
    await timers.fire();
    await timers.fire();
    assert.equal(shown.length, 2, 'reading, then the count once');
    watcher.stop();
    const asked = cli.asked.length;
    assert.equal(timers.pending.length, 0);
    assert.equal(cli.asked.length, asked);
});

test('a start that failed shows the runtime as not answering in the tray, and reads nothing until a pairing succeeds', async () => {
    const cli = fakeCli(() => page(['a']));
    const timers = handTimers();
    const shown: Attention[] = [];
    const log = memoryLog();
    const watcher = new AttentionWatcher({ cli, log, timers, show: (attention) => shown.push(attention), notify: () => undefined });
    watcher.unreachable();
    assert.deepEqual(shown, [{ state: 'unreachable' }]);
    assert.equal(trayView(shown[0]!).status, 'The runtime is not answering');
    assert.deepEqual(cli.asked, [], 'nothing is read before the first pairing');
    assert.equal(timers.pending.length, 0);
    assert.deepEqual(log.lines.map((line) => [line.name, line.fields]), [['tray_state', { State: 'unreachable' }]]);

    watcher.start();
    await timers.fire();
    assert.deepEqual(shown.map((attention) => attention.state), ['unreachable', 'unreachable', 'up']);
    watcher.unreachable();
    assert.equal(shown.length, 3, 'a watcher that reads shows what it read, not the failed start');
    watcher.stop();
});

test('the count’s log lines, read back, carry counts and states only: no name and no text the runtime answered', async (t) => {
    const directory = mkdtempSync(join(tmpdir(), 'jason-desktop-desk-'));
    t.after(() => rmSync(directory, { recursive: true, force: true }));
    let items = ['a'];
    let down = false;
    const cli = fakeCli(() => (down ? { exit: 3, stdout: '', stderr: 'planted-run-token-77 No runtime answered at http://127.0.0.1:41234/?token=planted-run-token-77' } : page(items)));
    const timers = handTimers();
    const watcher = new AttentionWatcher({ cli, log: fileLogger(directory), timers, show: () => undefined, notify: () => undefined });
    watcher.start();
    await timers.fire();
    items = ['a', 'b'];
    await timers.fire();
    down = true;
    await timers.fire();
    watcher.stop();
    const text = readdirSync(directory).map((name) => readFileSync(join(directory, name), 'utf8')).join('');
    for (const planted of ['Planted Campaign', 'Planted Person', 'planted-run-token-77', 'token=']) assert.equal(text.includes(planted), false, `${planted} reached the log`);
    const events = text.split(/\r?\n/).filter(Boolean).map((line) => JSON.parse(line) as Record<string, unknown>);
    assert.deepEqual(events.map((line) => [line.EventName, line.State ?? line.Approvals]), [['tray_state', 'up'], ['attention_notified', 2], ['tray_state', 'unreachable']]);
});

// ---- The keys -----------------------------------------------------------------------------------------------------

test('every key that sends the page a command sends one the page declares', () => {
    for (const binding of bindings) {
        if ('command' in binding.does) assert.ok(isDesktopCommand(binding.does.command), `${binding.label} is bound to ${binding.does.command}, which the page does not declare`);
    }
});

test('every key is an accelerator Electron reads, and no two keys are the same', () => {
    for (const binding of bindings) assert.match(binding.accelerator, acceleratorPattern, binding.label);
    assert.equal(new Set(bindings.map((binding) => binding.accelerator)).size, bindings.length);
    assert.equal(new Set(bindings.map((binding) => binding.label)).size, bindings.length);
});

test('the update item and the way back from the Demo have keys of their own, which no other key of the window takes', () => {
    // Where a window shows no menu bar and the desktop no tray, these two acts have no other way in.
    // One spelling for each key: CommandOrControl as CmdOrCtrl, the modifiers in one order.
    const plain = (key: string) => {
        const parts = key.replace(/CommandOrControl/g, 'CmdOrCtrl').split('+');
        return [...parts.slice(0, -1).sort(), parts.at(-1)].join('+');
    };
    const taken = [
        ...bindings.map((binding) => binding.accelerator),
        'CmdOrCtrl+Q', // Quit Jason
        'CmdOrCtrl+K', // the console's palette
        // The Edit and Window menus' own roles and full screen, as Electron 44 gives them on each system.
        'CmdOrCtrl+Z', 'Shift+CmdOrCtrl+Z', 'Control+Y', 'CmdOrCtrl+X', 'CmdOrCtrl+C', 'CmdOrCtrl+V', 'CmdOrCtrl+A',
        'CmdOrCtrl+M', 'CmdOrCtrl+W', 'F11', 'Command+H', 'Command+Alt+H', 'Control+Command+F',
        // GNOME's input method takes Ctrl+Shift+U for a Unicode character while a text field has the focus.
        'CmdOrCtrl+Shift+U',
    ].map(plain);
    for (const key of Object.values(itemKeys)) {
        assert.match(key, acceleratorPattern, key);
        assert.ok(!taken.includes(plain(key)), `${key} is taken`);
    }
    assert.notEqual(itemKeys.update, itemKeys.back);
    // A person reads each as their system spells it.
    assert.equal(keyWords(itemKeys.back, 'linux'), 'Ctrl+Shift+L');
    assert.equal(keyWords(itemKeys.back, 'win32'), 'Ctrl+Shift+L');
    assert.equal(keyWords(itemKeys.back, 'darwin'), 'Cmd+Shift+L');
    assert.equal(keyWords(itemKeys.update, 'linux'), 'Ctrl+Shift+D');
    // The menu's two items carry them, in the window's menu and the tray's alike.
    const desk = readFileSync(join(root, 'src', 'desk.ts'), 'utf8');
    const method = (name: string) => desk.slice(desk.indexOf(`private ${name}(`), desk.indexOf('\n    }\n', desk.indexOf(`private ${name}(`)));
    assert.match(method('updateItems'), /accelerator: itemKeys\.update,/);
    assert.match(method('backItems'), /accelerator: itemKeys\.back,/);
    // A press of the update item goes through `pressItem`, which asks first when the key brought the install and installs
    // only on yes, asked in the desk's own box. The tray's menu has no key, and on Linux it reports a click with no mouse
    // button, which Electron counts as a key's (`triggeredByAccelerator`): a press there is always a click.
    assert.match(method('updateItems'), /click: \(_menuItem, _window, event\) => this\.pressUpdate\(item\.act, !inTray && event\.triggeredByAccelerator === true, 'menu'\),/);
    assert.ok(desk.includes('...this.updateItems(false),'), 'the window’s menu: its key asks');
    assert.match(method('renderTray'), /\.\.\.this\.updateItems\(true\),/);
    // The page and the versions-differ sentence take the update key's words from the desktop, and only where the item can
    // act (`updateKeyWords`): the seam's `updates.key` and the setup's sentence answer from the same function.
    const main = readFileSync(join(root, 'src', 'main.ts'), 'utf8');
    assert.ok(main.includes('const updateKey = () => updateKeyWords(updates !== null, updates?.active ?? false, process.platform);'), 'the key where the item can act');
    assert.ok(main.includes("handle(seam, 'updates.key', origin, updateKey, refused);"), 'updates.key answers it');
    assert.match(main, /\n {8}updateKey,\n/, 'the setup names it');
});

// The update item stands in the menu and at the foot of the page's Settings, and both are the one item: the page is
// answered the menu's own item, label and enabled alike, and its press is a click in the menu, through the one method
// the menu's click and key go through. No other way reaches `pressItem`.
test('the page’s update item is the menu’s own, and its press goes the one way the menu’s does', () => {
    const desk = readFileSync(join(root, 'src', 'desk.ts'), 'utf8');
    const main = readFileSync(join(root, 'src', 'main.ts'), 'utf8');
    const body = (name: string) => {
        const at = desk.indexOf(`\n    ${name}(`);
        return desk.slice(at, desk.indexOf('\n    }\n', at));
    };
    // One call of pressItem in the desktop's sources, in the one method, behind the guard of Remove What Jason Placed.
    const sources = readdirSync(join(root, 'src')).filter((name) => name.endsWith('.ts') && name !== 'updates.ts');
    const calls = sources.flatMap((name) => [...readFileSync(join(root, 'src', name), 'utf8').matchAll(/\bpressItem\(/g)].map(() => name));
    assert.deepEqual(calls, ['desk.ts']);
    const press = body('pressUpdate');
    assert.ok(press.startsWith("\n    pressUpdate(act: MenuItem['act'], byKey: boolean, from: 'menu' | 'page'): void {"));
    const pressed = 'void pressItem(updates, act, byKey, (question) => this.box(question)).then((said) => {';
    assert.ok(press.includes(pressed));
    assert.ok(press.indexOf('if (this.removing()) return;') < press.indexOf(pressed), 'the guard first');
    // The restart the deb's item offers once the system updated the package under the window is the desktop's own, not the
    // updater's: the same press, behind the same guard, and the same relaunch the notice's click asks for. A click restarts
    // at once; the key, which shows no label, asks first, as the install's key does: the restart stops the runtime, which
    // ends a running turn.
    const restart = "if (act === 'restart') {\n            const moved = this.deps.packageMoved?.() ?? null;\n            if (!byKey) this.deps.restart?.();\n            else if (moved !== null) void this.box(restartQuestion(moved, process.platform)).then((chosen) => chosen === 0 && this.deps.restart?.());\n            return;\n        }";
    assert.ok(press.indexOf('if (this.removing()) return;') < press.indexOf(restart) && press.indexOf(restart) < press.indexOf(pressed), 'the restart behind the guard, before the updater');
    assert.ok(main.includes('        restart: () => void restartIfOwed(),\n'));
    // Once at a time, the item and the notice alike (`restartOnce`).
    assert.ok(main.includes('const restartPackage = restartOnce(packageRestart);'));
    // The notice is held for as long as the window runs: one nothing refers to is collected, and its click with it, so a
    // click on it restarted nothing.
    assert.ok(main.includes('    let packageNotice: Notification | null = null;\n'));
    assert.ok(main.includes('packageNotice = new Notification({'));
    assert.ok(main.includes("packageNotice.on('click', () => void restartIfOwed());"));
    assert.equal(main.includes('const notice = new Notification('), false, 'no notice held by a local alone');
    // The same offer, item and notice, from the window's watch and from a start that finds this application's runtime of an
    // older build, which the system updated while no window was open; once, and never a restart of its own.
    assert.ok(
        main.includes(
            "const packageMoved = (): string | null =>\n        form?.form === 'deb' ? packageMovedTo(form, version, bundleVersion(packaged), { version: runtimeVersion, ours: runtimeIsOurs }) : onMac ? runtimeBehind(version, { version: runtimeVersion, ours: runtimeIsOurs }) : null;",
        ),
    );
    // Offered by the deb and by an installed application on macOS, and by nothing else: Windows and an AppImage read no
    // runtime again and offer no restart of their own.
    assert.ok(main.includes("const onMac = process.platform === 'darwin' && app.isPackaged;\n    const restarts = form?.form === 'deb' || onMac;"));
    // A start on macOS that asked over its window shows no notice of the same.
    assert.ok(main.includes("        toPage('updates.changed');\n        // Asked over the window at this very start: the item says it from here on.\n        if (restartAsked) return;"));
    assert.ok(main.includes("if (form?.form === 'deb') watchFile(join(packaged, 'version.json'), { interval: 60_000 }, offerPackageRestart);"));
    const started = main.indexOf('if (started.versionsDiffer) runtimeIsOurs = ');
    assert.ok(started > 0 && main.indexOf('        offerPackageRestart();\n', started) > started, 'offered once the start knows whose runtime it found');
    assert.equal(main.split('offerPackageRestart()').length - 1, 2, 'offered at the start alone, besides the watch: once it knows whose runtime it found, and on macOS as its set-up is held');
    // A press reads the runtime again first, and restarts only where the restart is still owed: after `jason runtime restart`
    // in a terminal the runtime is already this build's, and a restart would end a running turn for nothing. A re-pair with
    // a runtime started anew reads it too, so the item goes. Catches the offer standing, and acting, once it is done.
    const owed = main.slice(main.indexOf('const restartIfOwed = async () => {'), main.indexOf('};', main.indexOf('const restartIfOwed = async () => {')));
    assert.ok(owed.includes('if (restarts) await readRuntimeAgain().catch(() => undefined);'), owed);
    assert.ok(owed.includes('if (packageMoved() !== null) await restartPackage();'), owed);
    assert.equal(main.split('restartPackage()').length - 1, 1, 'restarted only where still owed');
    assert.equal(main.split('restartIfOwed()').length - 1, 2, 'by the item and the notice alone');
    // A runtime that does not answer leaves the offer standing: a hung old build is the one the restart is for.
    assert.ok(main.includes("runtimeVersion = runtimeVersionIn((await cli.run(['runtime', 'status'])).stdout) ?? runtimeVersion;"));
    assert.ok(main.includes("paired: () => {\n            begin();\n            if (restarts) void readRuntimeAgain().catch(() => undefined).then(resumeSetup);\n        },"));
    // Its runtime stopped, the window goes quiet before the relaunch, as an update's install makes it.
    assert.ok(main.includes('    const packageRestart = {\n        stopRuntime: stopCarriedRuntime,\n        relaunch: () => {\n            quitting = true;\n            repairer.stop();\n            modeDeps.relaunch();\n        },'));
    // What a check the person asked for found: asked from the menu, the tray or the key, whose menu closes or shows no
    // label, it comes as a notification too, whose click opens the window on Settings' Update section; asked from
    // Settings, the page's line alone says it. The sentence is in the item's answer either way (`updates.said`).
    assert.ok(press.includes("if (said !== null && from === 'menu') this.notify(updateNotice(said), () => this.send('navigate.update'));"));
    // A look the desktop makes by itself raises no notification: the one update notice is the press's, after a check the
    // person asked for (`said` is null for a look on the cadence).
    assert.equal(desk.split('updateNotice(').length - 1, 1, 'the press alone');
    assert.equal(main.includes('updateNotice('), false);
    // The tray icon's own click is as it was: it shows the window, and on macOS, where a click opens the tray's menu,
    // nothing more.
    assert.ok(desk.includes("        this.tray.on('click', () => {\n            if (process.platform !== 'darwin') this.show();\n        });\n"));
    assert.equal(desk.split('this.notify(').length - 1, 2, 'the attention watcher and the update check');
    assert.ok(desk.includes("notify: notifiesItself(process.platform) ? (text) => this.notify(text, () => this.send('navigate.attention')) : null,"), 'the attention notice, where the desktop notifies of its own, opens What Needs You');
    const notify = desk.slice(desk.indexOf('    private notify('), desk.indexOf('\n    }\n', desk.indexOf('    private notify(')));
    assert.ok(notify.includes('if (!Notification.isSupported()) return;'));
    assert.ok(notify.includes("notification.on('click', clicked);"));
    // The item the menu draws is the one the page is answered, disabled alike while Remove What Jason Placed runs, and
    // none in a demo run.
    const item = body('updateItem');
    assert.ok(item.includes('if (this.demo !== null) return null;'));
    assert.ok(item.includes("const item = menuItemOf(updates?.current ?? { step: 'idle' }, updates !== null, updates?.active ?? true, this.deps.packageMoved?.() ?? null);"));
    assert.ok(item.includes('return { ...item, enabled: item.enabled && !this.removing() };'));
    assert.match(desk.slice(desk.indexOf('private updateItems('), desk.indexOf('updateItem(): MenuItem | null')), /const item = this\.updateItem\(\);\n {8}if \(item === null\) return \[\];/);
    // The seam: the item answered with the desktop's version, its act never; a press is a click, never the key's.
    assert.ok(main.includes("handle(seam, 'updates.item', origin, () => updateAnswerOf(app.getVersion(), desk.updateItem(), updates?.said ?? null, desk.updateNewer(), desk.updateStep()), refused);"));
    // The version the page marks: the one the updater knows of and has not installed, or the one the system installed
    // under the deb's window until its restart; none in a demo run, which has no update item.
    const newer = body('updateNewer');
    assert.ok(newer.includes('if (this.demo !== null) return null;'), newer);
    assert.ok(newer.includes('return this.deps.updates?.known ?? this.deps.packageMoved?.() ?? null;'), newer);
    // The step the page's card shows: the updater's own, none in a demo run or where the updater is not active.
    const step = body('updateStep');
    assert.ok(step.includes('if (updates === null || !updates.active) return null;'), step);
    assert.ok(step.includes('return updateStepOf(updates.current, this.updateItem());'), step);
    assert.ok(main.includes("handle(seam, 'updates.press', origin, (label, options) => {\n        const act = actShown(desk.updateItem(), label);\n        desk.pressUpdate(act, pressAsks(act, options), 'page');\n    }, refused);"));
    assert.equal(main.split('desk.pressUpdate(').length - 1, 1, 'the seam presses once, as a click');
    // The page hears of every new drawing of the menu, so its item follows the menu's; the demo's run has no seam to tell.
    assert.ok(body('renderMenu').includes('this.renderTray();\n        this.deps.menuChanged?.();'));
    assert.ok(main.includes("        menuChanged: () => toPage('updates.changed'),\n    });"));
    assert.equal(main.split('menuChanged:').length - 1, 1, 'Live alone');
});

// The page's press acts on what the person saw: it sends the label it drew, and the desktop presses only while its item
// is enabled and says that very label. A step that moved on between the word of the change and the page's repaint is
// never pressed by a click meant for the step before: above all the install, which a click does without asking.
test('a press from the page acts only on the item it drew: the same label, enabled now', async () => {
    const item = (step: UpdateState) => menuItemOf(step, true, true);
    const offered = item({ step: 'offered', version: '0.48.6' });
    const downloaded = item({ step: 'downloaded', version: '0.48.6' });
    assert.equal(actShown(offered, 'Download Jason 0.48.6'), 'download');
    assert.equal(actShown(downloaded, 'Restart Jason and Its Runtime to Install 0.48.6'), 'install');
    // The item moved on from the label the person saw: nothing.
    assert.equal(actShown(downloaded, 'Download Jason 0.48.6'), null);
    assert.equal(actShown(item({ step: 'idle' }), 'Download Jason 0.48.6'), null);
    // Disabled now (a step under way, or Remove What Jason Placed running), no item, or no label: nothing.
    assert.equal(actShown(item({ step: 'downloading', version: '0.48.6' }), 'Downloading Jason 0.48.6…'), null);
    assert.equal(actShown({ ...offered, enabled: false }, 'Download Jason 0.48.6'), null);
    assert.equal(actShown(null, 'Check for Updates…'), null);
    for (const label of [undefined, null, 1, {}, ['Download Jason 0.48.6']]) assert.equal(actShown(offered, label), null);
    // Through the menu's own press: once with the current label, never with an old one, and never a question asked.
    const acts: string[] = [];
    const updater = {
        current: { step: 'downloaded', version: '0.48.6' } as UpdateState,
        check: async () => {
            acts.push('check');
            return null;
        },
        download: async () => void acts.push('download'),
        install: async () => {
            acts.push('install');
            return true;
        },
    };
    const ask = async () => {
        acts.push('asked');
        return 0;
    };
    await pressItem(updater, actShown(downloaded, 'Download Jason 0.48.6'), false, ask);
    assert.deepEqual(acts, [], 'the old label presses nothing');
    await pressItem(updater, actShown(downloaded, 'Restart Jason and Its Runtime to Install 0.48.6'), false, ask);
    assert.deepEqual(acts, ['install'], 'the current label presses once, as a click');
    // The page is answered the label and whether it is enabled, never the act.
    assert.deepEqual(updateAnswerOf('0.48.5', offered, null, '0.48.6'), { version: '0.48.5', item: { label: 'Download Jason 0.48.6', enabled: true }, said: null, newer: '0.48.6', step: null });
    assert.deepEqual(updateAnswerOf('0.48.5', null, null, null), { version: '0.48.5', item: null, said: null, newer: null, step: null });
    // What the person's last check found rides the same answer: no other member of the seam carries it.
    assert.deepEqual(updateAnswerOf('0.48.5', offered, 'Version 0.48.6 is available.', '0.48.6'), {
        version: '0.48.5',
        item: { label: 'Download Jason 0.48.6', enabled: true },
        said: 'Version 0.48.6 is available.',
        newer: '0.48.6',
        step: null,
    });
});

test('a packaged build offers no developer tools', () => {
    assert.ok(bindingsFor(false).some((binding) => 'window' in binding.does && binding.does.window === 'devtools'));
    assert.equal(bindingsFor(true).some((binding) => 'window' in binding.does && binding.does.window === 'devtools'), false);
});

test('a command reaches the window only while it shows the runtime’s own page', () => {
    assert.equal(mayCommand('http://127.0.0.1:41234/ui/#/attention', 'http://127.0.0.1:41234'), true);
    assert.equal(mayCommand('http://127.0.0.1:50000/ui/', 'http://127.0.0.1:41234'), false);
    assert.equal(mayCommand('file:///C:/app/shell/starting.html', 'http://127.0.0.1:41234'), false);
    assert.equal(mayCommand('http://127.0.0.1:41234/ui/', null), false);
    assert.equal(mayCommand('', 'http://127.0.0.1:41234'), false);
});

/** The members of the page's `DesktopCommand` union, read from its declaration file. */
function declaredCommands(file: string): string[] {
    const source = ts.createSourceFile(file, readFileSync(file, 'utf8'), ts.ScriptTarget.Latest, true);
    const found: string[] = [];
    source.forEachChild((node) => {
        if (!ts.isTypeAliasDeclaration(node) || node.name.text !== 'DesktopCommand') return;
        const members = ts.isUnionTypeNode(node.type) ? node.type.types : [node.type];
        for (const member of members) {
            if (ts.isLiteralTypeNode(member) && ts.isStringLiteral(member.literal)) found.push(member.literal.text);
        }
    });
    return found;
}

const pageDeclaration = join(root, '..', 'ui', 'src', 'platform', 'desktop.d.ts');

// The desktop's commands are the page's at the type level, as seam-types.test.ts holds the seam: `npm run check` is red
// when the page declares a command the desktop's list lacks, or the list names one the page does not declare. The list
// itself stays, for `isDesktopCommand` to read at run time.
type Equal<A, B> = (<T>() => T extends A ? 1 : 2) extends (<T>() => T extends B ? 1 : 2) ? true : false;
type Holds<Check extends true> = Check;
export type CommandsAreThePage = Holds<Equal<DesktopCommand, PageCommand>>;

test('the desktop’s list of commands is the page’s DesktopCommand, member for member and in order', () => {
    assert.ok(existsSync(pageDeclaration), `the page’s declaration ${pageDeclaration} is not in this tree`);
    assert.deepEqual([...desktopCommands], declaredCommands(pageDeclaration));
    // The update notice's click opens Settings on its Update section: a command of its own, which no key sends.
    assert.ok(isDesktopCommand('navigate.update'));
    assert.equal(bindings.some((binding) => 'command' in binding.does && binding.does.command === 'navigate.update'), false);
});

test('the update item says its step, and a press from the page asks first only when it says so at the install', async () => {
    const at = (state: UpdateState) => updateStepOf(state, menuItemOf(state, true, true));
    assert.equal(at({ step: 'offered', version: '0.48.6' }), 'offered');
    assert.equal(at({ step: 'downloading', version: '0.48.6' }), 'downloading');
    assert.equal(at({ step: 'downloaded', version: '0.48.6' }), 'downloaded');
    for (const state of [{ step: 'idle' }, { step: 'checking' }, { step: 'installing', version: '0.48.6' }] as UpdateState[]) assert.equal(at(state), null, state.step);
    // The deb's restart, a build that is not installed and a demo run have no step of the updater's.
    assert.equal(updateStepOf({ step: 'idle' }, menuItemOf({ step: 'idle' }, true, false, '0.48.6')), null);
    assert.equal(updateStepOf({ step: 'offered', version: '0.48.6' }, null), null);
    // The step rides the answer; an answer made without one says null.
    const offered = menuItemOf({ step: 'offered', version: '0.48.6' }, true, true);
    assert.equal(updateAnswerOf('0.48.5', offered, null, '0.48.6', 'offered').step, 'offered');
    assert.equal(updateAnswerOf('0.48.5', offered, null, '0.48.6').step, null);
    // Asking: only the install, and only when the press names it.
    const downloaded = menuItemOf({ step: 'downloaded', version: '0.48.6' }, true, true);
    const label = 'Restart Jason and Its Runtime to Install 0.48.6';
    assert.equal(pressAsks(actShown(downloaded, label), { ask: true }), true);
    assert.equal(pressAsks(actShown(downloaded, label), undefined), false);
    assert.equal(pressAsks(actShown(downloaded, label), { ask: 'yes' }), false);
    assert.equal(pressAsks(actShown(offered, 'Download Jason 0.48.6'), { ask: true }), false);
    assert.equal(pressAsks(actShown(downloaded, 'Download Jason 0.48.6'), { ask: true }), false, 'a label the item no longer says presses nothing');
    // The press that asks installs only after Restart and Install, and Not Now leaves the download waiting.
    const acts: string[] = [];
    const updater = {
        current: { step: 'downloaded', version: '0.48.6' } as UpdateState,
        check: async () => null,
        download: async () => undefined,
        install: async () => {
            acts.push('install');
            return true;
        },
    };
    const asked: string[] = [];
    const answer = (button: number) => async (question: { message: string; buttons: string[] }) => {
        asked.push(question.message);
        return button;
    };
    const act = actShown(downloaded, label);
    await pressItem(updater, act, pressAsks(act, { ask: true }), answer(1));
    assert.deepEqual(acts, [], 'Not Now installs nothing');
    assert.deepEqual(asked, ['Restart Jason and its runtime to install Jason 0.48.6?']);
    await pressItem(updater, act, pressAsks(act, { ask: true }), answer(0));
    assert.deepEqual(acts, ['install']);
    await pressItem(updater, act, pressAsks(act, undefined), answer(1));
    assert.deepEqual(acts, ['install', 'install'], 'a press with no ask installs at once, as Settings does');
    assert.equal(asked.length, 2);
});

test('a press that asks, at any step but downloaded, asks nothing and does what the press does today', async () => {
    const run = async (state: UpdateState, label: string, options: unknown) => {
        const acts: string[] = [];
        const updater = {
            current: state,
            check: async () => {
                acts.push('check');
                return null;
            },
            download: async () => {
                acts.push('download');
            },
            install: async () => {
                acts.push('install');
                return true;
            },
        };
        const asked: string[] = [];
        const item = menuItemOf(state, true, true);
        const act = actShown(item, label);
        assert.equal(pressAsks(act, options), false, `${state.step}: the press carries no ask to the updater`);
        await pressItem(updater, act, pressAsks(act, options), async (question) => {
            asked.push(question.message);
            return 0;
        });
        return { acts, asked };
    };
    const offered: UpdateState = { step: 'offered', version: '0.48.6' };
    const downloading: UpdateState = { step: 'downloading', version: '0.48.6' };
    const withAsk = await run(offered, 'Download Jason 0.48.6', { ask: true });
    assert.deepEqual(withAsk, await run(offered, 'Download Jason 0.48.6', undefined), 'offered: the same as a press with no ask');
    assert.deepEqual(withAsk, { acts: ['download'], asked: [] });
    const busy = await run(downloading, 'Downloading Jason 0.48.6…', { ask: true });
    assert.deepEqual(busy, await run(downloading, 'Downloading Jason 0.48.6…', undefined), 'downloading: the same as a press with no ask');
    assert.deepEqual(busy, { acts: [], asked: [] });
});

test('the asking install installs only if the updater is still at the step and version it asked about', async () => {
    const downloaded: UpdateState = { step: 'downloaded', version: '0.48.6' };
    const acts: string[] = [];
    const updater = {
        current: downloaded as UpdateState,
        check: async () => null,
        download: async () => undefined,
        install: async () => {
            acts.push('install');
            return true;
        },
    };
    const label = 'Restart Jason and Its Runtime to Install 0.48.6';
    const act = actShown(menuItemOf(downloaded, true, true), label);
    // A newer version came down while the box was open: the question named 0.48.6, so nothing is installed.
    await pressItem(updater, act, true, async () => {
        updater.current = { step: 'downloaded', version: '0.48.7' };
        return 0;
    });
    assert.deepEqual(acts, [], 'another version');
    // The step moved on while the box was open.
    updater.current = downloaded;
    await pressItem(updater, act, true, async () => {
        updater.current = { step: 'installing', version: '0.48.6' };
        return 0;
    });
    assert.deepEqual(acts, [], 'another step');
    // Nothing moved: Restart and Install installs.
    updater.current = downloaded;
    await pressItem(updater, act, true, async () => 0);
    assert.deepEqual(acts, ['install']);
});
