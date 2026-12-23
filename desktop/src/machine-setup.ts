/**
 * The machine set-up at a start, on macOS, Windows and Linux: the carried `jason install` (`docs/release-and-update.md` §9), which
 * puts `jason` where a new terminal finds it, deploys Jason's skills for Claude Code and Codex where each is found,
 * registers Claude Code's plugin for Jason's cards where an installation is there, and retires an older command-line
 * install; then the command line's finishing step, `jason update apply --finish` (§7), which brings the
 * plugin packages, the skills deployments and the UI up to the installed version, or finishes a carried update in flight
 * with the application at its version, the runtime's start included. The desktop runs both at a start where they have not
 * yet completed for the version the application carries, before the window's Demo or Live run goes on, and again on the
 * person's word from the Command Line item, which shows what the report said. On Linux it is run by the jason the deb
 * carries, or by an AppImage's copy under `<data>/desktop/bundle/<version>/`, never by its mount's, which ends with the run.
 *
 * - **Nothing under the data directory but a record of the desktop's own.** It is run with no `--roles`, so the routine
 *   writes nothing there; where it ran is `<data>/desktop/machine-setup.json`, which `isNewInstallation` counts among the
 *   desktop's own records, so a new installation's first start still opens on the Demo. The record is written only when
 *   both completed, so a run that did not get there runs again at the next start; `install_in_progress` and
 *   `update_in_progress`, another jason holding the update's lock, are `later`: no record, no failure.
 * - **Never between the person and the window.** A start runs it once. Live waits for it at most `liveWaitMs` and then
 *   goes on; the run is never ended by the desktop, and one past `setupLongMs` is said in the item as taking long. A
 *   failure is said in the item, which offers to put it back, and nothing is tried again in a loop.
 * - **A runtime it stops is started again.** Before the routine, whether a runtime answers on the data directory is read
 *   by a read that writes nothing (`jason runtime status`; none where there is no descriptor). After any outcome, a
 *   report, a refusal, no report or a run that ended after Live went on, where one answered before and none answers now,
 *   or the note that a start is owed stands (`<data>/run/start-owed.json`, §9), one is started from the carried file
 *   (`jason runtime start`): in Demo as in Live, and on Put Back alike, since whoever asked for the stop starts a runtime
 *   again. A start that runs no routine pays the note alone (`payOwedStart`); the desktop never writes one.
 * - **Never under a runtime of an earlier version** (`update-earlier-runtime.ts`), on macOS, where a new application dragged over
 *   the old one leaves the old one's runtime running: before anything else of a start's run the person is asked to restart
 *   it. Restart stops it and the run goes on with none up; anything else holds the whole set-up (`held`): neither the
 *   routine nor the finishing step runs, nothing is recorded, put back runs nothing, and the next start asks again. A set-up
 *   held is run in the open window once the runtime is this version's (`resume`).
 * - **The PATH it is told** is the login shell's own, as that shell printed it, or the empty value where it gave none, on
 *   macOS; never the desktop's, which adds places to it. Windows reads none.
 * - **Its report is shown as facts**: where a new terminal finds `jason`, only where the routine read it back as placed,
 *   and what a terminal already open types, the skills by the programs that read them, the routine's own sentences of
 *   what it left and why, and of what it did not do, and what became of a runtime it stopped. Never its JSON.
 */

import { accessSync, closeSync, constants, existsSync, mkdirSync, openSync, readFileSync, readSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, posix } from 'node:path';
import type { Cli, CliResult } from './cli.ts';
import type { EarlierRuntimeDoor } from './update-earlier-runtime.ts';
import { wrapperTarget } from './command-line.ts';
import type { Logger } from './log.ts';
import type { LinuxPackage } from './linux-package.ts';
import { sameFinalFile, type JasonOnPath } from './path-command.ts';
import { findOnPath } from './program-path.ts';
import { hosts } from './providers-model.ts';
import type { StopOutcome } from './own-runtime.ts';
import { hostWords } from './roles-profile.ts';

/**
 * How long Live waits for the start's run before it brings the installation up anyway. The run is left to end: a retired
 * install's runtime is drained for up to a minute and then stopped, and a stop that comes later is answered as one in time.
 */
export const liveWaitMs = 30_000;

/** Past this the Command Line item says the run is taking long; nothing else changes, and the run is never ended. */
export const setupLongMs = 300_000;

/** The routine's time limit, as `cli.ts` hands it to `execFile`: none. Node ends a child only where it is above 0. */
export const noLimit = 0;

/** How long the read of whether a runtime answers, and the start of one, are given: `installation.ts`'s own bounds. */
const lookLimitMs = 30_000;
const startLimitMs = 180_000;

/** Whether the Command Line item is the routine's status: on macOS, Windows and Linux. */
export function commandIsSetup(platform: NodeJS.Platform): boolean {
    return platform === 'darwin' || platform === 'win32' || platform === 'linux';
}

/** Whether a start runs the routine: an installed build; a development build's jason is the checkout's. */
export function setupOffered(platform: NodeJS.Platform, packaged: boolean): boolean {
    return packaged && commandIsSetup(platform);
}

/** The routine's arguments: on macOS and Linux the login shell's own PATH, or the empty value where it gave none; on Windows none. */
export function setupArguments(platform: NodeJS.Platform, terminalPath: string | null): string[] {
    return platform === 'win32' ? ['install'] : ['install', '--terminal-path', terminalPath ?? ''];
}

/** The routine's report, as the desktop reads it out of the document it prints. */
export interface SetupReport {
    version: string;
    executable: string;
    /**
     * The terminal command; null where the routine placed none. `placed` is whether a new terminal finds this jason, as the
     * routine read it back: a wrapper whose profile lines were refused, or a Path entry that was not written, is not.
     */
    command: { runs: string; placed: boolean; openShell: string; changed: boolean; profiles: string[]; takenBack: string[] } | null;
    /** One entry per skills root of an agent host found. */
    skills: { root: string; hosts: string[]; written: number; unchanged: number; leftAlone: string[] }[];
    /** What became of a runtime on the data directory: `not_running`, `running`, `stopped` or `would_not_stop`. */
    runtime: string;
    done: string[];
    left: string[];
    problems: string[];
    completed: boolean;
    /**
     * What became of the runtime's start at logon, in the routine's word (`registered`, `already`, `off`, `left`,
     * `no_installation`, `refused`, `unsupported`); absent where the routine said none, as one of a version before it.
     * `no_installation` is what Live's bringing up of a new installation runs the routine again for (`afterLive`).
     */
    logon?: string;
}

const isText = (value: unknown): value is string => typeof value === 'string';
const texts = (value: unknown): string[] | null => (Array.isArray(value) && value.every(isText) ? value : null);
const isObject = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);

/** Pure: the report a document says, or null for anything that is not one. */
export function reportOf(raw: unknown): SetupReport | null {
    if (!isObject(raw)) return null;
    const { version, executable, command, skills, runtime, done, left, problems, completed, logon } = raw;
    const doneSaid = texts(done);
    const leftSaid = texts(left);
    const problemsSaid = texts(problems);
    if (!isText(version) || !isText(executable) || !isText(runtime) || typeof completed !== 'boolean' || !Array.isArray(skills)) return null;
    if (doneSaid === null || leftSaid === null || problemsSaid === null) return null;
    let placed: SetupReport['command'] = null;
    if (command !== null) {
        if (!isObject(command)) return null;
        const profiles = texts(command.profiles);
        const takenBack = texts(command.taken_back);
        if (!isText(command.runs) || typeof command.placed !== 'boolean' || !isText(command.open_shell) || typeof command.changed !== 'boolean' || profiles === null || takenBack === null) return null;
        placed = { runs: command.runs, placed: command.placed, openShell: command.open_shell, changed: command.changed, profiles, takenBack };
    }
    const roots: SetupReport['skills'] = [];
    for (const entry of skills) {
        if (!isObject(entry)) return null;
        const hosts = texts(entry.hosts);
        const leftAlone = texts(entry.left_alone);
        if (!isText(entry.root) || hosts === null || leftAlone === null || typeof entry.written !== 'number' || typeof entry.unchanged !== 'number') return null;
        roots.push({ root: entry.root, hosts, written: entry.written, unchanged: entry.unchanged, leftAlone });
    }
    return { version, executable, command: placed, skills: roots, runtime, done: doneSaid, left: leftSaid, problems: problemsSaid, completed, ...(isText(logon) ? { logon } : {}) };
}

/**
 * What a run of the routine answered: its report, or why there is none, in its own sentence where it said one, or `later`
 * where another jason held the update's lock (`laterCodes`), which is no failure: the next start runs it again.
 */
export type SetupAnswer = { report: SetupReport } | { refused: string; vanishing?: true } | { later: string };

/**
 * The refusals that mean "later, at the next start", never a failure: another `jason install`, or an update, its finish or
 * a rollback, holds the update's lock (`docs/release-and-update.md` §7 and §9).
 */
export const laterCodes: readonly string[] = ['install_in_progress', 'update_in_progress'];

/**
 * The refusal of an application that runs from a place that goes away, a mounted disk image or a copy macOS runs from a
 * temporary place: the routine set nothing up and says to move Jason first. From there nothing on the machine changes:
 * no finishing step, no runtime started, no record, so each start from such a place asks again.
 */
export const vanishingCode = 'install_vanishing_place';

/** The error a CLI run printed as its document, its code and its sentence, or null. */
function errorOf(stdout: string): { code: string; message: string } | null {
    let parsed: unknown = null;
    try {
        parsed = JSON.parse(stdout);
    } catch {
        return null;
    }
    const error = isObject(parsed) && isObject(parsed.error) ? parsed.error : null;
    return error !== null && isText(error.message) && error.message !== '' ? { code: isText(error.code) ? error.code : '', message: error.message } : null;
}

/** The error sentence a CLI run printed as its document, or null. */
function errorSaid(stdout: string): string | null {
    return errorOf(stdout)?.message ?? null;
}

/** Pure: a run's answer from what the CLI gave back. */
export function answerOf(result: CliResult): SetupAnswer {
    if (result.exit === -1) return { refused: 'jason install could not be started, or ended before it printed a report.' };
    const error = errorOf(result.stdout);
    if (error !== null) {
        if (laterCodes.includes(error.code)) return { later: error.message };
        return error.code === vanishingCode ? { refused: error.message, vanishing: true } : { refused: error.message };
    }
    let parsed: unknown = null;
    try {
        parsed = JSON.parse(result.stdout);
    } catch {
        parsed = null;
    }
    const report = reportOf(parsed);
    return report === null ? { refused: `jason install exited ${result.exit} and printed no report.` } : { report };
}

/**
 * The runtime on the data directory, as the set-up's caller asks after it: whether one answers, by a read that writes
 * nothing, and the start of one from the carried file. `start` answers null where it started one, else why not.
 */
export interface RuntimeDoor {
    answers(): Promise<boolean>;
    start(): Promise<string | null>;
}

/**
 * The door through the carried jason: `jason runtime status`, which reads the descriptor and asks the runtime, run only
 * where the descriptor `<data>/run/runtime.json` is there: with none, or no data directory, no runtime answers and no
 * jason is run, so a new installation's first start writes nothing by asking. And `jason runtime start`.
 */
export function runtimeDoor(cli: Cli, runFile: string, exists: (path: string) => boolean = existsSync): RuntimeDoor {
    return {
        async answers() {
            if (!exists(runFile)) return false;
            return (await cli.run(['runtime', 'status'], { timeoutMs: lookLimitMs })).exit === 0;
        },
        async start() {
            const result = await cli.run(['runtime', 'start'], { timeoutMs: startLimitMs });
            if (result.exit === 0) return null;
            return errorSaid(result.stdout) ?? `jason runtime start exited ${result.exit}.`;
        },
    };
}

/**
 * What the desktop did for a runtime that answered before the routine, or was owed a start by the note, and did not answer
 * after it: started one, found one answering after its own start was refused (`answering`), or could not. `owed` where
 * none answered before and the note is what asked; `asked` where the person said to restart an earlier version's
 * (`EarlierRuntimeDoor`), and it was stopped for that.
 */
export type RuntimeAfter = ({ act: 'started' } | { act: 'answering' } | { act: 'not_started'; why: string }) & { owed?: true; asked?: true };

/**
 * The start of a runtime from the carried file, read again before it is said to have failed: a start refused because a
 * runtime came up meanwhile, Live's own or the finishing step's, is a runtime answering, not a failure.
 */
export async function startAgain(runtime: RuntimeDoor): Promise<{ act: 'started' } | { act: 'answering' } | { act: 'not_started'; why: string }> {
    const failed = await runtime.start().catch(messageOf);
    if (failed === null) return { act: 'started' };
    return (await runtime.answers().catch(() => false)) ? { act: 'answering' } : { act: 'not_started', why: failed };
}

/**
 * Pure but for what it is given: the jason a Linux Demo start pays the note from, where no set-up runs: a deb's or a
 * folder's own, and an AppImage's copy under `<data>/desktop/bundle/<version>/` where an earlier Live start made it, never
 * its mount's, which ends with the run; null where there is none. A Live start brings a runtime up itself.
 */
export function linuxOwedJason(form: LinuxPackage, packaged: string, bundles: string, version: string | null, exists: (path: string) => boolean): string | null {
    if (form.form !== 'appimage') return posix.join(packaged, 'jason');
    if (version === null) return null;
    const copy = posix.join(bundles, version, 'jason');
    return exists(copy) ? copy : null;
}

/** What a start did about the note that a start is owed (`docs/release-and-update.md` §9). */
export type OwedStart = { act: 'none' } | { act: 'answering' } | { act: 'started' } | { act: 'not_started'; why: string };

/**
 * The note that a start is owed, paid: where `<data>/run/start-owed.json` stands and no runtime answers on the data
 * directory, one is started from the carried file. The note is the routine's, an installer's stop's or a hand's; the
 * desktop never writes one, and never removes one: a runtime's own start does.
 */
export async function payOwedStart(owed: { note: string; exists(path: string): boolean; runtime: RuntimeDoor; log: Logger }): Promise<OwedStart> {
    if (!owed.exists(owed.note)) return { act: 'none' };
    if (await owed.runtime.answers().catch(() => false)) return { act: 'answering' };
    const after = await startAgain(owed.runtime);
    owed.log.info('start_owed_paid', { Started: after.act !== 'not_started' });
    return after;
}

/**
 * Where the routine last ran, by the desktop's own record: the version, the place the application ran from (its carried
 * jason), and the report of a run that completed. A record an earlier desktop wrote names no place.
 */
export interface SetupRecord {
    ranFor: string | null;
    ranFrom: string | null;
    report: SetupReport | null;
}

const noRecord: SetupRecord = { ranFor: null, ranFrom: null, report: null };

/**
 * Pure: whether the record stands for this version run from this place, so a start runs no set-up. A start from another
 * place, the same version opened from Applications after its disk image, sets up again; on Windows the case of a place's
 * letters does not count.
 */
export function recordHolds(record: SetupRecord, version: string | null, executable: string, platform: NodeJS.Platform): boolean {
    if (record.report === null || record.ranFrom === null || record.ranFor !== version) return false;
    return platform === 'win32' ? record.ranFrom.toLowerCase() === executable.toLowerCase() : record.ranFrom === executable;
}

/** The record, or none where it is missing, cannot be read or is not one. */
export function readSetupRecord(file: string): SetupRecord {
    let raw: unknown;
    try {
        raw = JSON.parse(readFileSync(file, 'utf8'));
    } catch {
        return noRecord;
    }
    if (!isObject(raw) || !isText(raw.ran_for)) return noRecord;
    const report = reportOf(raw.report);
    return report === null ? noRecord : { ranFor: raw.ran_for, ranFrom: isText(raw.ran_from) ? raw.ran_from : null, report };
}

/** Writes the record whole, through a file beside it renamed over it, the place it ran from and the report as printed. */
export function writeSetupRecord(file: string, version: string, place: string, printed: unknown): void {
    mkdirSync(dirname(file), { recursive: true });
    const temporary = `${file}.${process.pid}.tmp`;
    try {
        writeFileSync(temporary, `${JSON.stringify({ ran_for: version, ran_from: place, report: printed }, null, 2)}\n`, { mode: 0o600 });
        renameSync(temporary, file);
    } catch (error) {
        rmSync(temporary, { force: true });
        throw error;
    }
}

/** Where the set-up stands, as the Command Line item shows it. */
export type SetupState =
    /** A development build, or a system where the routine is not run. */
    | { state: 'unoffered' }
    /** Offered, and nothing of a run of this version to show. */
    | { state: 'idle' }
    /** The person is being asked to restart the runtime of an earlier version, before anything is run. */
    | { state: 'asking'; runtime: string }
    /** Not run, and not recorded, while that runtime runs on: until it is restarted, or the next start asks again. */
    | { state: 'held'; runtime: string }
    /** `long` once it has run past `setupLongMs`. */
    | { state: 'running'; long?: boolean }
    /** `later` where the routine reported and the finishing step was left for the next start. */
    | { state: 'reported'; report: SetupReport; runtimeAfter?: RuntimeAfter; later?: string }
    /** `vanishing` where the application runs from a place that goes away (`vanishingCode`). */
    | { state: 'refused'; why: string; runtimeAfter?: RuntimeAfter; vanishing?: true }
    /** The update's lock held by another jason: nothing set up, no record, and the next start runs it again. */
    | { state: 'later'; why: string; runtimeAfter?: RuntimeAfter };

export interface MachineSetupDeps {
    /** The carried jason. */
    cli: Cli;
    /** Its path, which the item names. */
    executable: string;
    /** The version the application carries; null where the bundle names none, and nothing is run. */
    version: string | null;
    platform: NodeJS.Platform;
    /** `setupOffered`'s answer. */
    offered: boolean;
    /** `<data>/desktop/machine-setup.json`. */
    record: string;
    /** The login shell's own PATH, or null where it printed none. */
    terminalPath(): Promise<string | null>;
    /** The runtime on the data directory (`runtimeDoor`), read before and after each run. */
    runtime: RuntimeDoor;
    log: Logger;
    /** Past how long a run is said as taking long; `setupLongMs` unless a test names another. */
    longAfterMs?: number;
    /**
     * The command line's finishing step, `jason update apply --finish` (`docs/release-and-update.md` §7, `finishingOf`):
     * with no update in flight it brings the plugin packages, the recorded skills deployments and the UI up to the version
     * installed and starts no runtime; with a carried update in flight and the application at its version it finishes that
     * update, the runtime's start included. Run after every routine that was not `later`, so an update in flight is
     * finished even where the routine did not get everywhere; the record is written only when both completed. Absent, the
     * routine alone decides (a test's set-up).
     */
    finishingStep?(): Promise<FinishingStep>;
    /**
     * `<data>/run/start-owed.json`: where it stands after the routine, or at a start that runs none, and no runtime
     * answers, one is started from the carried file (`payOwedStart`). Absent, no note is read.
     */
    startOwed?: string;
    /** Whether a path is there; `existsSync` unless a test names another. */
    exists?(path: string): boolean;
    /**
     * The runtime of an earlier version a start finds under this application, and the question about it
     * (`update-earlier-runtime.ts`), on macOS. Absent, no start looks and none is held.
     */
    earlier?: EarlierRuntimeDoor;
}

/**
 * What the finishing step answered: whether it completed, and its sentences of what it did not do; `later` where another
 * jason held the update's lock, or an update stands before the swap with the application not yet its version, which is
 * no failure and is tried again at the next start.
 */
export interface FinishingStep {
    completed: boolean;
    problems: string[];
    later?: string;
}

/** The finishing step's arguments: the carried jason's own, its feed its default (`docs/release-and-update.md` §7). */
export const finishArguments: readonly string[] = ['update', 'apply', '--finish'];

/**
 * Pure: the finishing step's answer from what `jason update apply --finish` gave back. Two documents are a success: with
 * no update in flight, the finishing step's own (`version`, `data_dir`, `data_dir_found`, `installation_found`, `complete`,
 * `parts`), done where `complete` says so, a part `not_done` said by its reason, and done with nothing to say where
 * `installation_found` is false: the command line's is the one definition of an installation being there, and where none is,
 * as on a fresh machine's first start, it read and made nothing and nothing is left to finish; with an update in flight past the swap, or the application at
 * its version, the update's (`from`, `to`, `step`, `steps`), done where it reached `complete`. A refusal by `laterCodes`
 * is `later`; any other refusal, a usage error and no document are not done.
 */
export function finishingOf(result: CliResult): FinishingStep {
    if (result.exit === -1) return { completed: false, problems: ['jason update apply --finish could not be started, or ended before it printed an answer.'] };
    const error = errorOf(result.stdout);
    if (error !== null) return laterCodes.includes(error.code) ? { completed: false, problems: [], later: error.message } : { completed: false, problems: [error.message] };
    let parsed: unknown = null;
    try {
        parsed = JSON.parse(result.stdout);
    } catch {
        parsed = null;
    }
    // No installation to bring up is nothing left undone. A data directory it could not list is a refusal, above: not done.
    if (result.exit === 0 && isObject(parsed) && parsed.installation_found === false && Array.isArray(parsed.parts)) return { completed: true, problems: [] };
    if (result.exit === 0 && isObject(parsed) && typeof parsed.complete === 'boolean' && Array.isArray(parsed.parts)) {
        const problems = parsed.parts.flatMap((part: unknown) =>
            isObject(part) && part.state === 'not_done' ? [`${isText(part.part) ? part.part : 'a part'}: ${isText(part.reason) ? part.reason : 'not done'}`] : [],
        );
        return { completed: parsed.complete && problems.length === 0, problems: parsed.complete || problems.length > 0 ? problems : ['The finishing step did not complete.'] };
    }
    if (result.exit === 0 && isObject(parsed) && isText(parsed.step) && isText(parsed.to)) {
        return parsed.step === 'complete' ? { completed: true, problems: [] } : { completed: false, problems: [`The update to ${parsed.to} stands at '${parsed.step}'.`] };
    }
    return { completed: false, problems: [`jason update apply --finish exited ${result.exit} and printed no answer.`] };
}

const messageOf = (error: unknown): string => (error instanceof Error ? error.message : String(error));

/** What stood before a start's run (`EarlierRuntimeDoor`): nothing, a restart the person asked for, or the hold. */
type Before = 'clear' | 'restart' | 'held';

/** Why a run was made: a start, the person's put back, Live's bringing up of a new installation, or a held one once the runtime was restarted. */
type RunWhy = 'start' | 'put_back' | 'live' | 'restarted';

export class MachineSetup {
    readonly #deps: MachineSetupDeps;
    #state: SetupState;
    #running: Promise<SetupState> | null = null;
    #atStart: Promise<void> | null = null;
    #afterLive: Promise<void> | null = null;
    /** The look at an earlier runtime, its question and its stop: what a start does before its run. */
    #before: Promise<Before> | null = null;
    /** Up from the question's asking to its end, the stop included: a person's answer has no bound. */
    #question: Promise<void> | null = null;
    #resuming: Promise<boolean> | null = null;
    #changed: (() => void)[] = [];

    constructor(deps: MachineSetupDeps) {
        this.#deps = deps;
        this.#state = deps.offered ? this.#recorded() : { state: 'unoffered' };
    }

    /** What the record of an earlier run shows: its report where it stands for this version from this place. */
    #recorded(): SetupState {
        const { record, version, executable, platform } = this.#deps;
        const kept = readSetupRecord(record);
        return recordHolds(kept, version, executable, platform) && kept.report !== null ? { state: 'reported', report: kept.report } : { state: 'idle' };
    }

    get state(): SetupState {
        return this.#state;
    }

    /** Whether the set-up is held for a runtime of an earlier version (`EarlierRuntimeDoor`). */
    get held(): boolean {
        return this.#state.state === 'held';
    }

    get executable(): string {
        return this.#deps.executable;
    }

    get platform(): NodeJS.Platform {
        return this.#deps.platform;
    }

    /** Told whenever the state changes, the menu to draw again. */
    onChanged(changed: () => void): void {
        this.#changed.push(changed);
    }

    /**
     * The start's run: once a start, where it is offered and the record names another version than the one carried, or
     * another place than the one this application runs from, or none; that run pays the note that a start is owed after
     * it. A start that runs no routine pays the note alone (`payOwedStart`), in Demo as in Live. Where a runtime of an
     * earlier version runs under this application, neither goes on before the person said to restart it, whatever the
     * record says: an earlier candidate may have placed this version's packages under it already.
     */
    atStart(): Promise<void> {
        this.#atStart ??= (async () => {
            this.#before = this.#clearOfEarlier();
            const before = await this.#before;
            if (before === 'held') return;
            if (this.#due()) {
                await this.#run('start', before === 'restart');
                return;
            }
            const { startOwed, runtime, log } = this.#deps;
            // The person said to restart it: one is started even where the CLI could write no note of it.
            if (before === 'restart' && !(await runtime.answers().catch(() => false))) await startAgain(runtime);
            else if (startOwed !== undefined) await payOwedStart({ note: startOwed, exists: this.#exists, runtime, log });
        })();
        return this.#atStart;
    }

    /** Whether a start owes the set-up: offered, and not recorded for this version from this place. */
    #due(): boolean {
        const { offered, version, record, executable, platform } = this.#deps;
        return offered && version !== null && !recordHolds(readSetupRecord(record), version, executable, platform);
    }

    /**
     * Whether a start may go on: at once where no runtime of an earlier version runs under this application (`clear`), and
     * where one does, only once the person said to restart it and it stopped, or had been stopped or restarted by hand
     * while they were asked (`restart`: a runtime is to run once the set-up ended). Anything else holds the set-up, and so
     * does an earlier runtime of this application's that did not answer, about which nobody is asked.
     */
    async #clearOfEarlier(): Promise<Before> {
        const { earlier, offered, version, log } = this.#deps;
        if (earlier === undefined || !offered || version === null) return 'clear';
        const look = await earlier.look().catch(() => null);
        if (look?.kind === 'silent') {
            log.warn('earlier_runtime_silent', { RuntimeVersion: look.runtime, BundleVersion: version });
            this.#set({ state: 'held', runtime: look.runtime });
            return 'held';
        }
        if (look?.kind !== 'earlier') return 'clear';
        const { runtime } = look;
        const shown = this.#state;
        let over: () => void = () => undefined;
        this.#question = new Promise((resolve) => (over = resolve));
        this.#set({ state: 'asking', runtime });
        try {
            const answer = await earlier.ask(runtime).catch(() => 'unshown' as const);
            log.info('earlier_runtime_asked', { RuntimeVersion: runtime, BundleVersion: version, Answer: answer });
            if (answer === 'restart') {
                const stopped = await earlier.stop().catch((): StopOutcome => ({ kind: 'failed', exit: -1 }));
                if (stopped.kind !== 'failed' && stopped.kind !== 'unanswered') {
                    this.#set(shown);
                    return 'restart';
                }
                log.warn('earlier_runtime_kept', { Outcome: stopped.kind });
                earlier.refused(stopped);
            }
            this.#set({ state: 'held', runtime });
            return 'held';
        } finally {
            this.#question = null;
            over();
        }
    }

    /**
     * The set-up that is held, run once the runtime is no longer the earlier one: restarted in a terminal, or gone and
     * started again by the window. While that runtime runs on, or one does not answer, which may be it, nothing is run.
     * True to the one call that ran it: the page it placed is to be loaded anew.
     */
    resume(): Promise<boolean> {
        if (this.#resuming !== null) return this.#resuming.then(() => false);
        this.#resuming = (async () => {
            if (!this.held || (await this.#deps.earlier?.look().catch(() => null))?.kind !== 'clear') return false;
            const due = this.#due();
            if (due) await this.#run('restarted');
            else this.#set(this.#recorded());
            return due;
        })().finally(() => {
            this.#resuming = null;
        });
        return this.#resuming;
    }

    readonly #exists = (path: string): boolean => (this.#deps.exists ?? existsSync)(path);

    /** Whether the note that a start is owed stands. */
    #owed(): boolean {
        return this.#deps.startOwed !== undefined && this.#exists(this.#deps.startOwed);
    }

    /** Resolves once the start's run has ended, at once where the start runs none. */
    async settled(): Promise<void> {
        await (this.#atStart ?? Promise.resolve());
    }

    /**
     * Resolves once the run under way has ended (`ended`), the start's or a put back's, or once `boundMs` has passed with it
     * still running (`running`), whichever is first; the run itself goes on either way. While a person is being asked to
     * restart an earlier runtime no bound runs: it begins again once they have answered.
     */
    settledWithin(boundMs: number): Promise<'ended' | 'running'> {
        return this.#endedWithin(this.#running ?? this.#atStart, boundMs);
    }

    /** The same for what a start does before its run: the look at an earlier runtime, and the question where it asks one. */
    askedWithin(boundMs: number): Promise<'ended' | 'running'> {
        return this.#endedWithin(this.#before, boundMs);
    }

    async #endedWithin(run: Promise<unknown> | null, boundMs: number): Promise<'ended' | 'running'> {
        if (run === null) return 'ended';
        for (;;) {
            const how = await this.#bounded(run, boundMs);
            if (how === 'ended' || this.#question === null) return how;
            await this.#question;
        }
    }

    async #bounded(run: Promise<unknown>, boundMs: number): Promise<'ended' | 'running'> {
        let timer: ReturnType<typeof setTimeout> | undefined;
        const bound = new Promise<'running'>((resolve) => {
            timer = setTimeout(() => resolve('running'), boundMs);
        });
        try {
            return await Promise.race([run.then(() => 'ended' as const), bound]);
        } finally {
            clearTimeout(timer);
        }
    }

    /**
     * Once Live has brought up the installation: the routine once more, where the run this start shows found no
     * installation in the data directory (`logon` `no_installation`), so that it registers the runtime's start at logon now
     * that there is one to start. The registration is still the routine's alone; the desktop only runs it again. Once a
     * start, after the run under way has ended; anything else runs nothing.
     */
    afterLive(): Promise<void> {
        this.#afterLive ??= (async () => {
            if (!this.#deps.offered || this.#deps.version === null) return;
            await this.settled();
            if (this.#running !== null) await this.#running;
            if (this.#state.state === 'reported' && this.#state.report.logon === 'no_installation') await this.#run('live');
        })();
        return this.#afterLive;
    }

    /** Put back, on the person's word: the routine run again, unless it is running already, or held or asked about for an earlier runtime. */
    putBack(): Promise<SetupState> {
        if (!this.#deps.offered || this.#deps.version === null || this.held || this.#question !== null) return Promise.resolve(this.#state);
        return this.#run('put_back');
    }

    #run(why: RunWhy, restart = false): Promise<SetupState> {
        if (this.#running !== null) return this.#running;
        this.#set({ state: 'running' });
        // Said once, as taking long; the run is never ended for it.
        const long = setTimeout(() => {
            if (this.#state.state === 'running') this.#set({ state: 'running', long: true });
        }, this.#deps.longAfterMs ?? setupLongMs);
        long.unref?.();
        this.#running = (async (): Promise<SetupState> => {
            const { runtime, log } = this.#deps;
            // Whether a runtime answers on the data directory before the routine, which may stop it.
            // One the person said to restart, and that was stopped for it, is taken for one that answered.
            const before = restart || (await runtime.answers().catch(() => false));
            let next: Extract<SetupState, { state: 'reported' | 'refused' | 'later' }>;
            try {
                next = await this.#routine(why);
            } catch (error) {
                next = { state: 'refused', why: messageOf(error) };
            }
            // From a place that goes away no runtime is started either: nothing on the machine changes from there.
            if (next.state === 'refused' && next.vanishing === true) return next;
            // After any outcome: one answered before, or the note says a start is owed, and none answers now, so one is
            // started from the carried file.
            const owed = !before && this.#owed();
            if ((!before && !owed) || (await runtime.answers().catch(() => false))) return next;
            const after = await startAgain(runtime);
            log.info('machine_setup_runtime', { Why: why, Started: after.act !== 'not_started' });
            return { ...next, runtimeAfter: { ...after, ...(owed ? { owed: true as const } : {}), ...(restart ? { asked: true as const } : {}) } };
        })().then((next) => {
            clearTimeout(long);
            this.#running = null;
            this.#set(next);
            return next;
        });
        return this.#running;
    }

    /**
     * One run of the routine and the finishing step after it, the record written where both completed. A routine refused
     * as `later` runs no finishing step, which would meet the same lock; any other outcome runs it, so a carried update in
     * flight is finished at this start whatever the routine came to.
     */
    async #routine(why: RunWhy): Promise<Extract<SetupState, { state: 'reported' | 'refused' | 'later' }>> {
        const { cli, platform, log, record } = this.#deps;
        const version = this.#deps.version ?? '';
        let terminalPath: string | null = null;
        if (platform !== 'win32') terminalPath = await this.#deps.terminalPath().catch(() => null);
        // No time limit: a routine ended mid-write would leave a runtime draining or a retirement half done.
        const result = await cli.run(setupArguments(platform, terminalPath), { timeoutMs: noLimit });
        const answer = answerOf(result);
        const routineDone = 'report' in answer && answer.report.completed && result.exit === 0;
        log.info('machine_setup_ran', { Why: why, Exit: result.exit, Completed: routineDone });
        if ('later' in answer) {
            log.info('machine_setup_later', { Why: why });
            return { state: 'later', why: answer.later };
        }
        // From a place that goes away: said in the item, and nothing after it, the finishing step and the record included.
        if ('refused' in answer && answer.vanishing === true) return { state: 'refused', why: answer.refused, vanishing: true };
        let finishing: FinishingStep | null = null;
        if (this.#deps.finishingStep !== undefined) {
            finishing = await this.#deps.finishingStep().catch((error: unknown) => ({ completed: false, problems: [`The finishing step did not run: ${messageOf(error)}`] }));
            log.info('machine_setup_finished', { Why: why, Completed: finishing.completed, Later: finishing.later !== undefined });
        }
        const completed = routineDone && (finishing === null || finishing.completed);
        if (completed) {
            try {
                writeSetupRecord(record, version, this.#deps.executable, JSON.parse(result.stdout));
            } catch {
                log.warn('machine_setup_unrecorded', { Version: version });
            }
        }
        const notDone = finishing === null || finishing.completed || finishing.later !== undefined ? [] : finishing.problems;
        if (!('report' in answer)) return { state: 'refused', why: [answer.refused, ...notDone.map((problem) => `Not done: ${problem}`)].join(' ') };
        // What the finishing step did not do is said beside the routine's own problems; one left for later, apart.
        const report = notDone.length === 0 ? answer.report : { ...answer.report, problems: [...answer.report.problems, ...notDone], completed: false };
        return finishing?.later !== undefined ? { state: 'reported', report, later: finishing.later } : { state: 'reported', report };
    }

    #set(next: SetupState): void {
        this.#state = next;
        for (const changed of this.#changed) changed();
    }
}

/**
 * Live's bringing up of the installation, given once more where it failed while the start's set-up still ran: a carried
 * update in flight refuses a runtime's start from `kept` on, and the finishing step that finishes it may outlast the bound
 * Live waits, so a start refused meanwhile is tried again once that run has ended, the page saying first what it waits
 * for (`waiting`, `finishWaitSentence`). A failure with no run going on is Live's own, as before.
 */
export async function startAfterSetup<T>(start: () => Promise<T>, setup: { readonly state: SetupState; settled(): Promise<void> } | null, waiting: () => Promise<void> = async () => undefined): Promise<T> {
    try {
        return await start();
    } catch (error) {
        if (setup === null || setup.state.state !== 'running') throw error;
        await waiting().catch(() => undefined);
        await setup.settled();
        return start();
    }
}

/** How long Live's start waits, at most, for an update that holds the runtime's start, and how often it asks again. */
export const updateWaitMs = 10 * 60_000;
export const updatePollMs = 5_000;

/**
 * Live's start, past the bound of an update that still held it: no failed start, and nothing settled. Its message is what
 * the page says: `stillUpdatingSentence`, and where the last failure was not an update's code but was counted as the
 * update holding the start (the set-up answered `later`), the start's own last sentence after it, so the truth is on the
 * screen too.
 */
export class StillUpdating extends Error {
    /** The start's own last sentence, where its last failure was not an update's code; null where it was. */
    readonly own: string | null;
    constructor(own: string | null = null) {
        super(own === null ? stillUpdatingSentence : `${stillUpdatingSentence} ${ownWords}${own}`);
        this.own = own;
    }
}

/** What leads the start's own last sentence where the page says it beside `stillUpdatingSentence`. */
export const ownWords = 'The last start of the runtime said: ';

/** What the page says while Live's start waits for an update that holds it. */
export const updateWaitSentence = 'An update of this installation is still being finished; Jason starts the runtime once it has ended…';

/** What the page says where the wait passed its bound. */
export const stillUpdatingSentence =
    'An update of this installation is still being finished, so Jason did not start the runtime. Start Jason again once it has ended; jason update status says where it stands.';

/**
 * Pure but for what it is given: whether a failure of Live's start is an update holding it, which is waited for and never
 * settles a first start as failed: `jason runtime start` refused `update_in_progress` or `install_in_progress`, or any
 * failure but a refused layout or database where the set-up met the update's lock and answered `later`.
 */
export function updateHolds(error: unknown, setup: SetupState | null, kinds: { busy(error: unknown): boolean; refusedData(error: unknown): boolean }): boolean {
    if (kinds.busy(error)) return true;
    if (kinds.refusedData(error) || setup === null) return false;
    return setup.state === 'later' || (setup.state === 'reported' && setup.later !== undefined);
}

/**
 * Live's bringing up of the installation where an update holds it (`updateHolds`): tried again every `pollMs` until it
 * starts or fails otherwise, the page saying once what it waits for. Past `boundMs` with the update still holding it,
 * `StillUpdating` is thrown, which settles nothing: the version is neither kept nor refused, and the next start decides.
 * The lock itself is never touched: it is asked about only by the start being refused.
 */
export async function startPastUpdate<T>(
    start: () => Promise<T>,
    deps: {
        holds(error: unknown): boolean;
        /** Whether the failure is an update's own code (`update_in_progress`, `install_in_progress`); absent, every one is. */
        busy?(error: unknown): boolean;
        waiting(): Promise<void>;
        sleep(ms: number): Promise<void>;
        now(): number;
        boundMs?: number;
        pollMs?: number;
    },
): Promise<T> {
    const deadline = deps.now() + (deps.boundMs ?? updateWaitMs);
    let said = false;
    for (;;) {
        try {
            return await start();
        } catch (error) {
            if (!deps.holds(error)) throw error;
            if (deps.now() >= deadline) throw new StillUpdating(deps.busy === undefined || deps.busy(error) ? null : messageOf(error));
            if (!said) {
                said = true;
                await deps.waiting().catch(() => undefined);
            }
            await deps.sleep(deps.pollMs ?? updatePollMs);
        }
    }
}

/** What the page says while Live waits for the set-up's finishing step before it starts the runtime again. */
export const finishWaitSentence = 'Waiting for the set-up to finish updating this installation, which starts the runtime; Jason opens once it has.';

/**
 * The mode switch's relaunch, held for the set-up's run up to `liveWaitMs` where one runs, the page saying so first: a
 * relaunch quits this process, and a routine that is its child would otherwise be cut off mid-write. Past the bound the
 * relaunch goes on and the routine is left to end on its own. A person's Quit is never held.
 */
export async function beforeRelaunch(setup: { readonly state: SetupState; settledWithin(boundMs: number): Promise<'ended' | 'running'> } | null, say: () => Promise<void>): Promise<void> {
    if (setup === null || setup.state.state !== 'running') return;
    await say().catch(() => undefined);
    await setup.settledWithin(liveWaitMs);
}

/** What the page says while the mode switch's relaunch waits for the set-up. */
export const relaunchWaitSentence = 'Finishing the set-up of jason and the skills before Jason starts again; this waits thirty seconds at most…';

/** What the starting page says while Live waits for the start's run. */
export const settingUpSentence = 'Putting jason where a terminal finds it, and the skills where your agents read them…';

/** What the item says of a run past `setupLongMs`. */
export const takingLongSentence = 'The set-up is taking long: it has run for over five minutes, and it is left to finish.';

/** The act's label in the Command Line submenu. */
export const putBackLabel = 'Put Back jason and the Skills…';

/** The routine's host words, by the names the desktop already shows for them (`providers-model.ts`). */
const hostNames: Readonly<Record<string, string>> = Object.fromEntries(hosts.flatMap((host) => (hostWords[host.id] === undefined ? [] : [[hostWords[host.id], host.label]])));

/** Pure: the report as lines a person reads. */
export function reportLines(report: SetupReport): string[] {
    const lines: string[] = [];
    if (report.command === null || !report.command.placed) {
        // Said only where the routine read the command back as placed; what stopped it is among the problems below.
        lines.push('jason is not yet where a new terminal finds it.');
    } else {
        lines.push(`A new terminal finds jason through ${report.command.runs}.`);
        lines.push(`A terminal that was already open finds it by its full path only: ${report.command.openShell}.`);
    }
    for (const root of report.skills) {
        if (root.hosts.length === 0) continue;
        lines.push(`Jason’s skills for ${root.hosts.map((host) => hostNames[host] ?? host).join(' and ')}: ${root.root}`);
    }
    lines.push(...report.left, ...report.problems.map((problem) => `Not done: ${problem}`));
    return lines;
}

/** Pure: what became of a runtime that answered before the run and not after it, where the desktop started one or tried. */
export function runtimeLines(after: RuntimeAfter | undefined, report: SetupReport | null): string[] {
    if (after === undefined) return [];
    const stopped = after.asked === true
        ? 'The runtime of the earlier version was stopped, as you asked'
        : after.owed === true
            ? 'A runtime was stopped for an install or an update and was owed a start'
            : report?.runtime === 'stopped'
              ? 'The set-up stopped the runtime of the older command-line install'
              : 'The runtime that was running stopped while the set-up ran';
    if (after.act === 'started') return [`${stopped}; Jason Desktop started one again from its own jason.`];
    if (after.act === 'answering') return [`${stopped}; a runtime answers on it again.`];
    return [`${stopped}, and starting one again did not work: ${after.why} \`jason runtime start\` starts one.`];
}

/** What the item says of a finishing step, or a whole set-up, left for the next start. */
export function laterLine(why: string): string {
    return `Left for the next start, since another jason holds the update: ${why}`;
}

/** What the item says of a set-up held for a runtime of an earlier version. */
export function heldLine(runtime: string): string {
    return `The set-up of this version waits: Jason’s runtime is still ${runtime.split('+')[0]}. Restarting it runs the set-up.`;
}

/** Pure: the Command Line submenu on macOS and Windows: the executable, where the set-up stands, and put back. */
export function setupMenuOf(state: SetupState, executable: string): { lines: string[]; acts: { label: string; act: 'put_back' }[] } {
    const lines = [`The jason executable: ${executable}`];
    const putBack = [{ label: putBackLabel, act: 'put_back' as const }];
    switch (state.state) {
        case 'unoffered':
            return { lines: [...lines, 'A development build sets nothing up: its jason is the checkout’s.'], acts: [] };
        case 'running':
            return { lines: [...lines, state.long === true ? takingLongSentence : settingUpSentence], acts: [] };
        // Nothing is offered while the runtime is the earlier one: put back would place this version's packages under it.
        case 'asking':
        case 'held':
            return { lines: [...lines, heldLine(state.runtime)], acts: [] };
        case 'idle':
            return { lines: [...lines, 'No set-up of this version is recorded.'], acts: putBack };
        case 'refused':
            return { lines: [...lines, `The set-up did not finish: ${state.why}`, ...runtimeLines(state.runtimeAfter, null)], acts: putBack };
        case 'later':
            return { lines: [...lines, laterLine(state.why), ...runtimeLines(state.runtimeAfter, null)], acts: putBack };
        case 'reported':
            return {
                lines: [...lines, ...reportLines(state.report), ...(state.later === undefined ? [] : [laterLine(state.later)]), ...runtimeLines(state.runtimeAfter, state.report)],
                acts: putBack,
            };
    }
}

/** Pure: what put back asks before it runs, naming what it writes on the system it runs on. */
export function putBackQuestion(platform: NodeJS.Platform, executable: string): { message: string; detail: string; button: string } {
    const command =
        platform === 'win32'
            ? 'It adds the folder that file is in to your account’s Path, and takes back the jason command files an earlier Jason Desktop put in WindowsApps.'
            : 'It writes ~/.local/bin/jason, which runs that file, and where a new terminal’s PATH lacks ~/.local/bin it adds the installer’s two lines to your shell profiles.';
    return {
        message: 'Put back jason and the skills?',
        detail: [
            `This runs ${executable} install.`,
            command,
            'It deploys Jason’s skills for Claude Code and Codex where they are installed, and leaves a skill of your own under the same name as it is.',
            'An older command-line install of Jason is retired, and a runtime running from it is stopped and then started again from this application’s jason.',
        ].join(' '),
        button: 'Put It Back',
    };
}

/** Pure: what put back tells once it ran, in the routine's own sentences. */
export function putBackTold(state: SetupState): { type: 'info' | 'warning'; message: string; detail: string } {
    if (state.state === 'reported') {
        const { report } = state;
        const runtime = runtimeLines(state.runtimeAfter, report);
        const runtimeFailed = state.runtimeAfter?.act === 'not_started';
        const later = state.later === undefined ? [] : [laterLine(state.later)];
        if (report.completed && !runtimeFailed) return { type: 'info', message: 'jason and the skills are in place.', detail: [...report.done, ...report.left, ...later, ...runtime].join('\n') };
        return { type: 'warning', message: 'Part of the set-up did not get there.', detail: [...report.problems.map((problem) => `Not done: ${problem}`), ...runtime, ...report.done, ...report.left].join('\n') };
    }
    if (state.state === 'refused') return { type: 'warning', message: 'The set-up did not run.', detail: [state.why, ...runtimeLines(state.runtimeAfter, null)].join('\n') };
    if (state.state === 'later') return { type: 'info', message: 'The set-up waits for the update.', detail: [laterLine(state.why), ...runtimeLines(state.runtimeAfter, null)].join('\n') };
    return { type: 'warning', message: 'The set-up did not run.', detail: setupMenuOf(state, '').lines.slice(1).join('\n') };
}

export interface JasonLook {
    platform: NodeJS.Platform;
    /** The PATH an editor is started with: the desktop's. */
    path: string;
    pathext?: string | undefined;
    executable: string;
    /** `JASON_DATA_DIR` when the desktop runs with one. */
    dataDirectory: string | null;
    isProgram(file: string): boolean;
    /** A file's text, or null where it cannot be read. */
    read(file: string): string | null;
}

/**
 * Pure but for what it is given: which `jason` the PATH finds by name on macOS and Windows, for Open in. This window's: the
 * carried file, by its path or a link, or the routine's wrapper running it with the data directory the desktop runs on;
 * another; or none. No way out is named, since the item's one act is put back.
 */
export function jasonOnPath(look: JasonLook): JasonOnPath {
    const found = findOnPath('jason', { platform: look.platform, path: look.path, pathext: look.pathext, isProgram: (file) => look.isProgram(file) });
    if (found === null) return { found: 'none' };
    if (sameFinalFile(look.platform, found, look.executable)) return { found: 'this' };
    const text = look.read(found);
    const target = text === null ? null : wrapperTarget(text);
    return target !== null && target.executable === look.executable && target.dataDirectory === look.dataDirectory ? { found: 'this' } : { found: 'other' };
}

/**
 * The first bytes of a file as text, or null where it cannot be read: a wrapper of ours is a few lines, and what the PATH
 * finds may be an executable of many megabytes, which is never read whole.
 */
export function readHead(file: string, cap = 4096): string | null {
    let descriptor: number | null = null;
    try {
        descriptor = openSync(file, 'r');
        const buffer = Buffer.alloc(cap);
        const read = readSync(descriptor, buffer, 0, cap, 0);
        return buffer.subarray(0, read).toString('utf8');
    } catch {
        return null;
    } finally {
        if (descriptor !== null) closeSync(descriptor);
    }
}

/** Whether this account may write a path, as `access(2)` answers. */
export function writable(path: string): boolean {
    try {
        accessSync(path, constants.W_OK);
        return true;
    } catch {
        return false;
    }
}

/**
 * Pure: where Jason is on macOS and whether its update can write there: Squirrel.Mac installs as this account only where
 * the application and the folder it is in are both writable, and otherwise asks for an administrator's password. Null on
 * every other system. The application copies itself nowhere.
 */
export function placeLine(platform: NodeJS.Platform, application: string, canWrite: (path: string) => boolean): string | null {
    if (platform !== 'darwin') return null;
    return canWrite(application) && canWrite(posix.dirname(application))
        ? `Jason is in ${application}, which an update can write to.`
        : `Jason is in ${application}, which this account cannot write to, so an update asks for an administrator’s password.`;
}
