// The include compiled with the pinned template's own check, and run. The line-by-line rows in installer-processes.test.ts
// read the include as text; these compile it with makensis, the version app-builder-lib 26.18.0 downloads for a pack
// (out/toolsets/windows.js, getLegacyNsisBin: "nsis-3.0.4.1"), together with the template's real CHECK_APP_RUNNING and
// IS_POWERSHELL_AVAILABLE (templates/nsis/include/allowOnlyOneInstallerInstance.nsh), nothing of either replaced, and run
// the result silently over a scratch folder. A replaced IS_POWERSHELL_AVAILABLE is what once hid that a setup started from
// a PowerShell 7 session took PowerShell for absent: these rows run with that session's module path inherited.
//
// The harness around the two is the least a script needs to compile them: the application's executable name, the three
// sentences the include names from the template's messages, whether the run is an update (a run given --updated), and the
// installation folder, which a setup takes from /D=. Two forms, by the order each pinned entry point runs our hooks in:
// the installer's .onInit runs preInit first (templates/nsis/installer.nsi), and its install section the check
// (installSection.nsh); the uninstaller's un.onInit runs the check before any hook of ours (uninstaller.nsh, un.onInit).
//
// They run on Windows where electron-builder's NSIS is on this machine - in its cache once a pack has run, or where
// ELECTRON_BUILDER_NSIS_DIR names it - and where PowerShell 7 is, whose module path they inherit.

import assert from 'node:assert/strict';
import { type ChildProcess, execFileSync, spawn } from 'node:child_process';
import { copyFileSync, existsSync, linkSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after, before, describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';

const desktop = join(dirname(fileURLToPath(import.meta.url)), '..');
const include = join(desktop, 'installer', 'uninstall.nsh');
const templateIncludes = join(desktop, 'node_modules', 'app-builder-lib', 'templates', 'nsis', 'include');

/** The NSIS bundle a pack of this desktop compiles with, where this machine has it, as electron-builder finds it. */
function nsisBundle(): string | null {
    const named = process.env.ELECTRON_BUILDER_NSIS_DIR;
    if (named && existsSync(join(named, 'Bin', 'makensis.exe'))) return named;
    const cache = process.env.ELECTRON_BUILDER_CACHE ?? (process.env.LOCALAPPDATA ? join(process.env.LOCALAPPDATA, 'electron-builder', 'Cache') : null);
    const versions = cache === null ? null : join(cache, 'nsis-3.0.4.1');
    if (versions === null || !existsSync(versions)) return null;
    for (const name of readdirSync(versions)) {
        const bundle = join(versions, name);
        if (statSync(bundle).isDirectory() && existsSync(join(bundle, 'Bin', 'makensis.exe'))) return bundle;
    }
    return null;
}

/** The module path a PowerShell 7 session hands every program it starts, read from PowerShell 7 itself. */
function pwshModulePath(): string | null {
    try {
        return execFileSync('pwsh', ['-NoProfile', '-NonInteractive', '-Command', '[Console]::Out.Write($env:PSModulePath)'], { encoding: 'utf8', windowsHide: true });
    } catch {
        return null;
    }
}

const powershell = join(process.env.SystemRoot ?? 'C:\\Windows', 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');

/**
 * Whether the template's own test of PowerShell's policy, run as it ships, fails for Windows PowerShell started with this
 * module path: what makes the inherited path a hazard on this machine at all.
 */
function policyTestFails(modulePath: string): boolean {
    try {
        execFileSync(powershell, ['-NoProfile', '-NonInteractive', '-C', "if ((Get-ExecutionPolicy -Scope Process) -eq 'Restricted') { exit 1 } else { exit 0 }"], {
            env: { ...process.env, PSModulePath: modulePath },
            stdio: 'ignore',
            windowsHide: true,
        });
        return false;
    } catch {
        return true;
    }
}

const bundle = process.platform === 'win32' ? nsisBundle() : null;
const inherited = bundle === null ? null : pwshModulePath();
const skip = process.platform !== 'win32'
    ? 'a setup is Windows’ own'
    : bundle === null
        ? 'electron-builder’s NSIS 3.0.4.1 is not on this machine: a pack (npm run package) puts it in its cache, or ELECTRON_BUILDER_NSIS_DIR names it'
        : inherited === null
            ? 'PowerShell 7 is not on this machine, so there is no module path of its to inherit'
            : !policyTestFails(inherited)
                ? 'Windows PowerShell started with PowerShell 7’s module path loads its own modules on this machine, so the path is no hazard here'
                : false;

type Form = 'installer' | 'uninstaller';

/**
 * The harness, as above: the include, then the template's check, run in the order the form's entry point runs them.
 * `watched` takes the run for one a person watches while it stays silent, so the template's boxes still answer themselves
 * (rows below that answer the questions themselves need it); `source` is the include, or a copy a row changed.
 */
function harness(form: Form, output: string, source: string = include, watched = false): string {
    return [
        'Unicode true',
        'RequestExecutionLevel user',
        `OutFile "${output}"`,
        'Name "Jason"',
        '!include LogicLib.nsh',
        '!include FileFunc.nsh',
        ...(watched ? ['!macro _JasonWatched _a _b _t _f', '  StrCmp "" "watched" `${_t}` `${_f}`', '!macroend', '!undef Silent', '!define Silent `"" JasonWatched ""`'] : []),
        `!addincludedir "${templateIncludes}"`,
        '!define APP_EXECUTABLE_FILENAME "Jason.exe"',
        'Var HarnessUpdated',
        '!define isUpdated `"$HarnessUpdated" == "1"`',
        'LangString appRunning 1033 "Jason is running. Click OK to close it."',
        'LangString appClosing 1033 "Closing running Jason..."',
        'LangString uninstallFailed 1033 "Failed to uninstall old application files."',
        `!include "${source}"`,
        '!include "allowOnlyOneInstallerInstance.nsh"',
        'Function .onInit',
        '  StrCpy $HarnessUpdated "0"',
        '  ${GetParameters} $0',
        '  ClearErrors',
        '  ${GetOptions} $0 "--updated" $1',
        '  ${IfNot} ${Errors}',
        '    StrCpy $HarnessUpdated "1"',
        '  ${EndIf}',
        ...(form === 'installer' ? ['  !ifmacrodef preInit', '    !insertmacro preInit', '  !endif'] : ['  !insertmacro CHECK_APP_RUNNING']),
        'FunctionEnd',
        'Section',
        ...(form === 'installer' ? ['  !insertmacro CHECK_APP_RUNNING'] : []),
        'SectionEnd',
        '',
    ].join('\r\n');
}

/** Runs a compiled harness silently over `folder` with this environment, and says its exit code. */
function run(program: string, folder: string, env: NodeJS.ProcessEnv, extra: string[] = []): Promise<number | null> {
    return new Promise((resolve, reject) => {
        // /D= is the last argument and never quoted, as NSIS reads it.
        const child = spawn(program, ['/S', ...extra, `/D=${folder}`], { env, stdio: 'ignore', windowsHide: true, windowsVerbatimArguments: true });
        const bound = setTimeout(() => {
            child.kill();
            reject(new Error(`${program} did not end within two minutes`));
        }, 120_000);
        child.on('error', reject);
        child.on('exit', (code) => {
            clearTimeout(bound);
            resolve(code);
        });
    });
}

/** This environment, with the module path given or none, as a PowerShell 7 session or another caller would hand it on. */
function environment(modulePath: string | null, more: Record<string, string> = {}): NodeJS.ProcessEnv {
    const env: NodeJS.ProcessEnv = { ...process.env, ...more };
    for (const name of Object.keys(env)) if (name.toUpperCase() === 'PSMODULEPATH') delete env[name];
    if (modulePath !== null) env.PSModulePath = modulePath;
    return env;
}

describe('the include compiled with the template’s own check, run silently with PowerShell 7’s module path inherited', { skip }, () => {
    let scratch = '';
    const programs = new Map<Form, string>();
    const running: ChildProcess[] = [];

    before(() => {
        scratch = mkdtempSync(join(tmpdir(), 'jason-installer-compiled-'));
        for (const form of ['installer', 'uninstaller'] as const) {
            const source = join(scratch, `${form}.nsi`);
            const program = join(scratch, `${form}.exe`);
            writeFileSync(source, harness(form, program), 'utf8');
            execFileSync(join(bundle!, 'Bin', 'makensis.exe'), ['-WX', '-V1', '-INPUTCHARSET', 'UTF8', source], {
                env: { ...process.env, NSISDIR: bundle! },
                stdio: 'pipe',
                windowsHide: true,
            });
            programs.set(form, program);
        }
    });

    after(async () => {
        // Each stand-in is ended and waited for, so the folder that holds its image can go.
        await Promise.all(running.filter((child) => child.exitCode === null && child.signalCode === null).map((child) => new Promise((resolve) => {
            child.once('exit', resolve);
            child.kill();
        })));
        rmSync(scratch, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
    });

    /** A folder named for the row, holding a running stand-in for the application where the row says. */
    async function folder(name: string, applicationRuns: boolean): Promise<{ path: string; application: ChildProcess | null }> {
        const path = join(scratch, name);
        mkdirSync(path, { recursive: true });
        if (!applicationRuns) return { path, application: null };
        const image = join(path, 'Jason.exe');
        copyFileSync(process.execPath, image);
        const application = spawn(image, ['-e', 'setInterval(() => {}, 1000)'], { stdio: 'ignore', windowsHide: true });
        running.push(application);
        await new Promise((resolve) => setTimeout(resolve, 700));
        assert.equal(application.exitCode, null, 'the stand-in for the application did not start');
        return { path, application };
    }

    for (const form of ['installer', 'uninstaller'] as const) {
        test(`the ${form}, nothing running: it goes on, 0`, async () => {
            const { path } = await folder(`${form}-clean`, false);
            assert.equal(await run(programs.get(form)!, path, environment(inherited)), 0);
        });

        test(`the ${form}, the application running: it ends with 3 and leaves the application running`, async () => {
            const { path, application } = await folder(`${form}-running`, true);
            assert.equal(await run(programs.get(form)!, path, environment(inherited)), 3);
            assert.equal(application!.exitCode, null, 'the silent run ended the application');
        });

        test(`the ${form}, an update over the application that has quit: it goes on, 0`, async () => {
            const { path } = await folder(`${form}-update`, false);
            assert.equal(await run(programs.get(form)!, path, environment(inherited), ['--updated']), 0);
        });

        test(`the ${form}, an empty module path inherited: it goes on, 0`, async () => {
            const { path } = await folder(`${form}-empty`, false);
            assert.equal(await run(programs.get(form)!, path, environment('')), 0);
        });

        // PowerShell that is there and refuses to run anything is the template's own case of PowerShell not available: its
        // policy for this process, which Windows PowerShell reads from PSExecutionPolicyPreference, is Restricted.
        test(`the ${form}, PowerShell truly unavailable: a silent run still ends with 3, nothing running`, async () => {
            const { path } = await folder(`${form}-no-powershell`, false);
            assert.equal(await run(programs.get(form)!, path, environment(inherited, { PSExecutionPolicyPreference: 'Restricted' })), 3);
        });
    }
});

// A server of Jason's cards is the carried jason.exe started in the mode mcp-server: a read-only server of Claude Code's,
// which it starts again at the next card. The include ends one where it runs from the installation's own carried
// executable, at the point where a runtime would be stopped - after every question a person is asked - and treats every
// other process of that executable as before. These rows run the include as it ships, and three copies of it: the run
// taken for one a person watches, with every question answered Cancel, or OK, by the line that answers it put in the box's
// place (a test cannot click); and the end replaced by one that fails. The stand-ins are node itself, linked under the
// row's folder as resources\bundle\jason.exe and started with the exact command line a row gives.
const cardsSkip = process.platform !== 'win32'
    ? 'a setup is Windows’ own'
    : bundle === null
        ? 'electron-builder’s NSIS 3.0.4.1 is not on this machine: a pack (npm run package) puts it in its cache, or ELECTRON_BUILDER_NSIS_DIR names it'
        : false;

describe('the include compiled with the template’s own check, run over servers of Jason’s cards', { skip: cardsSkip }, () => {
    let scratch = '';
    const programs = new Map<string, string>();
    const running: ChildProcess[] = [];
    const shipped = readFileSync(include, 'utf8');

    /** The include with every `from` put as `to`, each found as many times as the row says. */
    function changed(name: string, changes: [from: string | RegExp, to: string, times: number][]): string {
        let text = shipped;
        for (const [from, to, times] of changes) {
            const found = typeof from === 'string' ? text.split(from).length - 1 : [...text.matchAll(new RegExp(from.source, 'gm'))].length;
            assert.equal(found, times, `the include holds ${String(from)} ${found} times`);
            text = typeof from === 'string' ? text.replaceAll(from, to) : text.replace(new RegExp(from.source, 'gm'), to);
        }
        const path = join(scratch, `${name}.nsh`);
        writeFileSync(path, text, 'utf8');
        return path;
    }

    // The three questions: about a runtime, twice, and about the application.
    const runtimeQuestion = 'MessageBox MB_OKCANCEL|MB_ICONEXCLAMATION "$R1" IDOK +3';
    const applicationQuestion = 'MessageBox MB_OKCANCEL|MB_ICONEXCLAMATION "$R1" /SD IDOK IDOK +2';

    /** What each program is compiled from: its form, its include and whether the run is taken for a watched one. */
    const builds: Record<string, () => [form: Form, source: string, watched: boolean]> = {
        installer: () => ['installer', include, false],
        uninstaller: () => ['uninstaller', include, false],
        // A Cancel goes on to the line after the box; an OK jumps as the box's own IDOK does.
        'watched-cancel': () => ['installer', changed('watched-cancel', [[runtimeQuestion, 'DetailPrint "Cancel: $R1"', 2], [applicationQuestion, 'DetailPrint "Cancel: $R1"', 1]]), true],
        'watched-ok': () => ['installer', changed('watched-ok', [[runtimeQuestion, 'Goto +3', 2], [applicationQuestion, 'Goto +2', 1]]), true],
        // The end fails outright, or after it has ended the servers.
        'end-fails': () => ['installer', changed('end-fails', [[/^!define JASON_CARDS_END `.*`$/, '!define JASON_CARDS_END `exit 7`', 1]]), false],
        'end-fails-late': () => ['installer', changed('end-fails-late', [[/^(!define JASON_CARDS_END `.*)`$/, '$1; exit 7`', 1]]), false],
    };

    /** A program compiled the first time a row asks for it, so a copy that cannot be made fails only its own rows. */
    function program(name: string): string {
        const made = programs.get(name);
        if (made !== undefined) return made;
        const [form, source, watched] = builds[name]!();
        const nsi = join(scratch, `${name}.nsi`);
        const output = join(scratch, `${name}.exe`);
        writeFileSync(nsi, harness(form, output, source, watched), 'utf8');
        execFileSync(join(bundle!, 'Bin', 'makensis.exe'), ['-WX', '-V1', '-INPUTCHARSET', 'UTF8', nsi], {
            env: { ...process.env, NSISDIR: bundle! },
            stdio: 'pipe',
            windowsHide: true,
        });
        programs.set(name, output);
        return output;
    }

    before(() => {
        scratch = mkdtempSync(join(tmpdir(), 'jason-installer-cards-'));
    });

    after(async () => {
        await Promise.all(running.filter((child) => child.exitCode === null && child.signalCode === null).map((child) => new Promise((resolve) => {
            child.once('exit', resolve);
            child.kill();
        })));
        rmSync(scratch, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
    });

    const alive = (child: ChildProcess) => child.exitCode === null && child.signalCode === null;

    /** Whether a child has ended, or ends within the time given. */
    function endsWithin(child: ChildProcess, ms: number): Promise<boolean> {
        if (!alive(child)) return Promise.resolve(true);
        return new Promise((resolve) => {
            const done = () => {
                clearTimeout(bound);
                resolve(true);
            };
            const bound = setTimeout(() => {
                child.off('exit', done);
                resolve(!alive(child));
            }, ms);
            child.once('exit', done);
        });
    }

    /**
     * An installation folder for the row, its carried executable a stand-in started with each command line given (a `%`
     * standing for the executable's quoted path), and the application running where the row says.
     */
    async function installation(name: string, lines: string[], applicationRuns = false): Promise<{ path: string; carried: ChildProcess[]; application: ChildProcess | null }> {
        const path = join(scratch, name);
        const image = join(path, 'resources', 'bundle', 'jason.exe');
        mkdirSync(dirname(image), { recursive: true });
        try {
            linkSync(process.execPath, image);
        } catch {
            copyFileSync(process.execPath, image);
        }
        const work = join(path, 'work');
        mkdirSync(work);
        for (const word of ['mcp-server', 'mcp-servers', 'runtime', 'x']) writeFileSync(join(work, word), 'setInterval(() => {}, 1 << 30);\n');
        const carried = lines.map((line) => spawn(image, [], { cwd: work, stdio: ['pipe', 'ignore', 'ignore'], windowsHide: true, windowsVerbatimArguments: true, argv0: line.replace('%', `"${image}"`) }));
        running.push(...carried);
        let application: ChildProcess | null = null;
        if (applicationRuns) {
            const app = join(path, 'Jason.exe');
            try {
                linkSync(process.execPath, app);
            } catch {
                copyFileSync(process.execPath, app);
            }
            application = spawn(app, ['-e', 'setInterval(() => {}, 1000)'], { stdio: 'ignore', windowsHide: true });
            running.push(application);
        }
        await new Promise((resolve) => setTimeout(resolve, 1000));
        for (const child of [...carried, ...(application === null ? [] : [application])]) assert.ok(alive(child), `a stand-in did not start: ${child.spawnargs.join(' ')}`);
        return { path, carried, application };
    }

    const cards = '% mcp-server --data-dir C:\\Users\\someone\\.jason';
    const runtime = '% runtime run --data-dir D:\\another';

    for (const form of ['installer', 'uninstaller'] as const) {
        test(`the ${form}, a server of Jason’s cards running from the carried executable: it ends it and goes on, 0`, async () => {
            const { path, carried } = await installation(`${form}-cards`, [cards, cards]);
            assert.equal(await run(program(form), path, environment(null)), 0);
            for (const child of carried) assert.ok(await endsWithin(child, 2000), 'a server of the cards was left running');
        });

        test(`the ${form}, an update over a server of Jason’s cards: it ends it and goes on, 0`, async () => {
            const { path, carried } = await installation(`${form}-cards-update`, [cards]);
            assert.equal(await run(program(form), path, environment(null), ['--updated']), 0);
            assert.ok(await endsWithin(carried[0]!, 2000), 'a server of the cards was left running');
        });
    }

    test('a runtime started with another data directory beside a server of the cards: the run still ends with 1, and the runtime is never ended', async () => {
        const { path, carried } = await installation('cards-and-runtime', [cards, runtime]);
        assert.equal(await run(program('installer'), path, environment(null)), 1);
        assert.ok(await endsWithin(carried[0]!, 2000), 'the server of the cards was left running');
        assert.equal(await endsWithin(carried[1]!, 300), false, 'the runtime was ended');
    });

    test('every other process of the carried executable is never ended by the step: the run ends with 1 and leaves each running', async () => {
        const { path, carried } = await installation('other-modes', [runtime, '% x mcp-server', '% mcp-servers', '% "mcp-server"', '% MCP-SERVER']);
        assert.equal(await run(program('installer'), path, environment(null)), 1);
        for (const child of carried) assert.equal(await endsWithin(child, 300), false, `ended: ${child.spawnargs.join(' ')}`);
    });

    test('a server of the cards of another installation is never ended: the run goes on, 0, and leaves it running', async () => {
        const elsewhere = await installation('another-installation', [cards]);
        const { path } = await installation('this-installation', []);
        assert.equal(await run(program('installer'), path, environment(null)), 0);
        assert.equal(await endsWithin(elsewhere.carried[0]!, 300), false, 'the other installation’s server was ended');
    });

    test('a run a person watches, with only servers of the cards running: nobody is asked, they are ended, 0', async () => {
        // Every question here is answered Cancel, so a question asked would end the run with 1.
        const { path, carried } = await installation('watched-cards', [cards, cards]);
        assert.equal(await run(program('watched-cancel'), path, environment(null)), 0);
        for (const child of carried) assert.ok(await endsWithin(child, 2000), 'a server of the cards was left running');
    });

    test('a run a person watches, a runtime beside a server of the cards, Cancel at the question: 1, and nothing is ended', async () => {
        const { path, carried } = await installation('watched-cancel-runtime', [cards, runtime]);
        assert.equal(await run(program('watched-cancel'), path, environment(null)), 1);
        for (const child of carried) assert.equal(await endsWithin(child, 300), false, `ended after a Cancel: ${child.spawnargs.join(' ')}`);
    });

    test('a run a person watches, the application beside a server of the cards, Cancel at the question: nothing is ended', async () => {
        const { path, carried, application } = await installation('watched-cancel-application', [cards], true);
        await run(program('watched-cancel'), path, environment(null));
        assert.equal(await endsWithin(carried[0]!, 300), false, 'the server of the cards was ended after a Cancel');
        assert.equal(await endsWithin(application!, 300), false, 'the application was ended after a Cancel');
    });

    test('a run a person watches, a runtime beside a server of the cards, OK at the question: the server is ended, the runtime is not, and the run ends with 1', async () => {
        const { path, carried } = await installation('watched-ok-runtime', [cards, runtime]);
        assert.equal(await run(program('watched-ok'), path, environment(null)), 1);
        assert.ok(await endsWithin(carried[0]!, 2000), 'the server of the cards was left running');
        assert.equal(await endsWithin(carried[1]!, 300), false, 'the runtime was ended');
    });

    test('the end failing outright changes nothing the looks decide: a server it left ends the run with 1, as before, left running', async () => {
        const { path, carried } = await installation('end-fails', [cards]);
        assert.equal(await run(program('end-fails'), path, environment(null)), 1);
        assert.equal(await endsWithin(carried[0]!, 300), false);
    });

    test('the end failing after it ended the servers is not read: the run goes on, 0', async () => {
        const { path, carried } = await installation('end-fails-late', [cards]);
        assert.equal(await run(program('end-fails-late'), path, environment(null)), 0);
        assert.ok(await endsWithin(carried[0]!, 2000));
    });
});
