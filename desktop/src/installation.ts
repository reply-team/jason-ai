/**
 * Bringing up the installation the CLI uses, through the CLI's own verbs: a runtime started only when none is up, the
 * UI build installed only when the runtime is the bundle's version and `jason status` says its UI is not ok, the skills deployed from the bundle, and the link
 * the CLI's pairing prints. Nothing here starts a runtime as the desktop's own child or writes the runtime's files.
 */

import { existsSync, mkdirSync, readFileSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { AgentFolderUnowned, afterSkillsDeploy, beforeSkillsDeploy, ownAgentFolder, replyRecord, skillsFolders } from './chat-agent-folder.ts';
import type { Programs } from './programs.ts';
import { replySkillsAtStart } from './reply-skills.ts';
import type { SkillsGate } from './skills-gate.ts';
import type { Cli, CliResult } from './cli.ts';
import { pairingLink, runtimeOrigin } from './descriptor.ts';
import type { Logger } from './log.ts';
import { dataNewerCode, layoutNewerCode, layoutUnreadableCode, type DesktopPaths } from './paths.ts';
import type { DesktopSettings } from './settings.ts';
import { runtimeVersionIn, statusFacts } from './setup-model.ts';

/** The verbs the desktop runs, by the words that name them; the log names a verb by these and nothing else. */
const verbs = ['status', 'runtime start', 'runtime status', 'runtime stop', 'runtime autostart', 'ui install', 'ui pair', 'skills install', 'plugin install', 'plugin reload', 'plugin list', 'route list', 'route set', 'campaign get', 'project get', 'session open', '--version'] as const;

export function verbOf(args: readonly string[]): string {
    const two = args.slice(0, 2).join(' ');
    return (verbs as readonly string[]).find((verb) => verb === two || verb === args[0]) ?? 'other';
}

/** The CLI with each run logged by its verb, its exit code and how long it took; never its arguments or its output. */
export function loggedCli(cli: Cli, log: Logger, clock: () => number = Date.now): Cli {
    return {
        async run(args, options) {
            const started = clock();
            const result = await cli.run(args, options);
            log.info('cli_exited', { Verb: verbOf(args), Exit: result.exit, ElapsedMs: clock() - started });
            return result;
        },
    };
}

export class StartFailed extends Error {
    readonly step: string;
    readonly exit: number;

    constructor(step: string, result: CliResult | null, said: string) {
        super(said);
        this.step = step;
        this.exit = result?.exit ?? -1;
    }
}

/**
 * `jason runtime start` refused the data directory's layout before it launched anything: a stamp newer than this build
 * runs, or one it cannot read. The message is the CLI's own sentence, as it printed it.
 */
export class LayoutRefused extends StartFailed {
    readonly code: typeof layoutNewerCode | typeof layoutUnreadableCode;

    constructor(result: CliResult, code: typeof layoutNewerCode | typeof layoutUnreadableCode, message: string) {
        super('layout', result, message);
        this.code = code;
    }
}

/**
 * `jason runtime start` answered that the runtime refused the database, which a newer Jason migrated (`data_newer`): no
 * runtime was started and nothing was changed. The message is the CLI's own sentence, which says to update.
 */
export class DataNewerRefused extends StartFailed {
    readonly code: typeof dataNewerCode = dataNewerCode;

    constructor(result: CliResult, message: string) {
        super('data', result, message);
    }
}

/**
 * `jason runtime start` refused because another jason holds the update's lock, or an update stands in flight from `kept`
 * on (`update_in_progress`, `install_in_progress`): the update's finish starts the runtime once it ends. Never a failed
 * first start of a version (`startPastUpdate`).
 */
export class UpdateBusy extends StartFailed {
    readonly code: string;

    constructor(result: CliResult, code: string, message: string) {
        super('runtime start', result, message);
        this.code = code;
    }
}

/** The refusal a failed `jason runtime start` printed where an update holds it, or null for any other failure. */
export function updateBusyIn(stdout: string): { code: 'update_in_progress' | 'install_in_progress'; message: string } | null {
    return refusalIn(stdout, ['update_in_progress', 'install_in_progress'] as const);
}

/** The error a failed CLI run printed on stdout, where its code is one of `codes` and it says a sentence; null otherwise. */
function refusalIn<Code extends string>(stdout: string, codes: readonly Code[]): { code: Code; message: string } | null {
    let parsed: unknown;
    try {
        parsed = JSON.parse(stdout);
    } catch {
        return null;
    }
    const error = (parsed as { error?: unknown } | null)?.error as { code?: unknown; message?: unknown } | undefined;
    if (typeof error !== 'object' || error === null || typeof error.message !== 'string' || error.message === '') return null;
    return (codes as readonly unknown[]).includes(error.code) ? { code: error.code as Code, message: error.message } : null;
}

/** The layout refusal a failed `jason runtime start` printed as its error on stdout, or null for any other failure. */
export function layoutRefusalIn(stdout: string): { code: typeof layoutNewerCode | typeof layoutUnreadableCode; message: string } | null {
    return refusalIn(stdout, [layoutNewerCode, layoutUnreadableCode] as const);
}

/** The sentence of a `data_newer` refusal a failed `jason runtime start` printed on stdout, or null for any other failure. */
export function dataNewerRefusalIn(stdout: string): string | null {
    return refusalIn(stdout, [dataNewerCode] as const)?.message ?? null;
}

export interface Started {
    origin: string;
    /** The pairing link `jason ui pair` printed. */
    link: string;
    runtimeVersion: string | null;
    /** Whether the runtime is another version than the bundle's, in which case its own UI was loaded as it is. */
    versionsDiffer: boolean;
}

export interface InstallationDeps {
    cli: Cli;
    paths: DesktopPaths;
    log: Logger;
    /** The folder the application carries the executable and the skills package in. */
    bundle: string;
    bundleVersion: string;
    settings: DesktopSettings;
    saveSettings(settings: DesktopSettings): void;
    /** The programs on the PATH, the Reply CLI among them, for the Reply skills a start deploys (`replySkillsAtStart`). */
    programs?: Pick<Programs, 'find' | 'run'>;
    /** The pass that puts the chat folder's top right (`ownAgentFolder`); a test gives one that fails. */
    ownChatFolder?: (chat: string, records: string) => boolean | void;
    /** Held from that pass to the last deploy into the chat folder, so a turn sent meanwhile waits (`SkillsGate`). */
    gate?: SkillsGate;
    /**
     * Whether the machine set-up is held for a runtime of an earlier version (`MachineSetup.held`): the chat's skills
     * recorded in its folder then stay the ones there, as everything else of this version waits for the restart.
     */
    held?: boolean;
}

function said(result: CliResult): string {
    return (result.stdout.trim() || result.stderr.trim()).slice(-2000);
}

function readOrigin(file: string): string | null {
    try {
        return runtimeOrigin(readFileSync(file, 'utf8'));
    } catch {
        return null;
    }
}

/** The `--feed` arguments for the verbs that take one, from the desktop's settings. */
export function feedArguments(settings: DesktopSettings): string[] {
    return settings.feed === null ? [] : ['--feed', settings.feed];
}

export async function startInstallation(deps: InstallationDeps): Promise<Started> {
    const { cli, paths, log } = deps;

    let facts = statusFacts((await cli.run(['status'])).stdout);
    if (!facts.runtimeUp) {
        log.info('runtime_starting', {});
        const start = await cli.run(['runtime', 'start'], { timeoutMs: 180_000 });
        if (start.exit !== 0) {
            log.error('runtime_start_failed', { Exit: start.exit });
            // A layout refusal is branched on by its code, never its words, and said in the CLI's words alone.
            const layout = layoutRefusalIn(start.stdout);
            if (layout !== null) {
                log.error('layout_refused', { Code: layout.code });
                throw new LayoutRefused(start, layout.code, layout.message);
            }
            // So is a database a newer Jason migrated, which the runtime refused before it changed the database.
            const newer = dataNewerRefusalIn(start.stdout);
            if (newer !== null) {
                log.error('data_newer_refused', { Code: dataNewerCode });
                throw new DataNewerRefused(start, newer);
            }
            // And so is an update that holds the start: waited for, never a failed start.
            const busy = updateBusyIn(start.stdout);
            if (busy !== null) {
                log.info('runtime_start_update_busy', { Code: busy.code });
                throw new UpdateBusy(start, busy.code, busy.message);
            }
            throw new StartFailed('runtime start', start, said(start) || 'jason runtime start did not start a runtime.');
        }
        facts = statusFacts((await cli.run(['status'])).stdout);
    }

    const origin = readOrigin(paths.runFile);
    if (origin === null) throw new StartFailed('run file', null, 'The runtime is up, but its run file names no address on this machine.');
    if (facts.runtimeUp) log.info('runtime_found', { Origin: origin });

    const runtimeVersion = runtimeVersionIn((await cli.run(['runtime', 'status'])).stdout);

    if (!facts.sameVersion) {
        log.warn('versions_differ', { RuntimeVersion: runtimeVersion ?? 'unknown', BundleVersion: deps.bundleVersion });
    } else if (facts.uiNeeded) {
        // Only when ui_module is not ok, so a start fetches nothing while the runtime serves this build's UI. An install
        // that fails stops the start only when there is no UI to show at all.
        const ui = await cli.run(['ui', 'install', ...feedArguments(deps.settings)], { timeoutMs: 300_000 });
        log.info('ui_installed', { Exit: ui.exit });
        if (ui.exit !== 0 && !facts.uiServed) throw new StartFailed('ui install', ui, said(ui) || 'jason ui install placed no UI, and the runtime serves none.');
    }

    mkdirSync(paths.chat, { recursive: true });
    // The skills gate is held from the pass over the chat folder to the last deploy into it, however the start ends: a turn
    // sent meanwhile waits for it.
    const release = deps.gate?.hold();
    try {
        // The chat folder's top is put right before anything is deployed into it, so a link a last turn left at .claude or
        // .agents is gone first; the deploy itself makes each skills folder a real one (`beforeSkillsDeploy`). A pass that
        // cannot finish is said by its code, and this start deploys nothing into the chat folder, the Reply skills included,
        // and keeps no mark that it did: the next start tries again, and a turn refuses on the same folder anyway.
        let topRight = true;
        let removedRecorded = false;
        try {
            removedRecorded = (deps.ownChatFolder ?? ownAgentFolder)(paths.chat, paths.skillsRecords) === true;
        } catch (error) {
            if (!(error instanceof AgentFolderUnowned)) throw error;
            log.warn('agent_folder_unowned', { Code: error.code });
            topRight = false;
        }
        // A chat skills folder whose deployment the desktop keeps no record of is deployed afresh (`beforeSkillsDeploy`), and
        // the Reply skills with it: their record goes too, so the step after the deploys copies them in again.
        // A recorded skill the pass found changed was removed with it: the folder is then as good as one with no record, so its
        // records go and this start deploys afresh.
        if (removedRecorded) for (const host of skillsFolders) rmSync(join(paths.skillsRecords, host.record), { force: true });
        const unrecorded = skillsFolders.some((host) => !existsSync(join(paths.skillsRecords, host.record)));
        if (unrecorded && topRight) rmSync(join(paths.skillsRecords, replyRecord), { force: true });
        // The desktop's record says what it deployed for this version, not what is still there: `jason uninstall` with the
        // data kept takes the role skills off and leaves the record, so a role root `jason status` finds with no deployment
        // gets the role skills again, and the chat folder, whose records still stand, nothing.
        const bundleDeployed = (deps.held === true || deps.settings.skillsDeployedFor === deps.bundleVersion) && !unrecorded;
        if (!bundleDeployed || facts.roleSkillsUnrecorded) {
            let deployed = true;
            if (facts.sameVersion) {
                const roles = await cli.run(['skills', 'install', '--roles-only', '--source', deps.bundle], { timeoutMs: 300_000 });
                log.info('skills_deployed', { Target: 'roles', Exit: roles.exit });
                deployed = roles.exit === 0;
            } else {
                deployed = false;
            }
            // --root names the directory the skills are deployed into. Claude Code started in the chat folder with project
            // settings reads them from .claude/skills there, and Codex from .agents/skills; the Reply skills are copied into
            // both folders.
            // The CLI's record of each deployment lives under <data>/desktop/skills-records, outside the chat folder: it is put
            // beside the skills for the CLI to read, and moved out again once the CLI has written it.
            if (topRight && !bundleDeployed) {
                const [claudeSkills, codexSkills] = skillsFolders;
                if (claudeSkills === undefined || codexSkills === undefined) throw new Error('The chat has two skills folders.');
                beforeSkillsDeploy(paths.chat, paths.skillsRecords, claudeSkills);
                const chat = await cli.run(['skills', 'install', '--root', join(paths.chat, '.claude', 'skills'), '--host', 'claude_code', '--source', deps.bundle], { timeoutMs: 300_000 });
                afterSkillsDeploy(paths.chat, paths.skillsRecords, claudeSkills);
                log.info('skills_deployed', { Target: 'chat_claude_code', Exit: chat.exit });
                beforeSkillsDeploy(paths.chat, paths.skillsRecords, codexSkills);
                const codex = await cli.run(['skills', 'install', '--root', join(paths.chat, '.agents', 'skills'), '--host', 'codex', '--source', deps.bundle], { timeoutMs: 300_000 });
                afterSkillsDeploy(paths.chat, paths.skillsRecords, codexSkills);
                log.info('skills_deployed', { Target: 'chat_codex', Exit: codex.exit });
                if (deployed && chat.exit === 0 && codex.exit === 0) deps.saveSettings({ ...deps.settings, skillsDeployedFor: deps.bundleVersion });
            }
        }
        // The Reply skills, for a person already signed in, while the desktop keeps no record of them.
        if (topRight && deps.programs !== undefined) await replySkillsAtStart(deps.programs, paths, log);
    } finally {
        release?.();
    }

    const pair = await cli.run(['ui', 'pair']);
    const link = pair.exit === 0 ? pairingLink(pair.stdout, origin) : null;
    if (link === null) throw new StartFailed('ui pair', pair, said(pair) || 'jason ui pair printed no link to the runtime’s UI.');

    return { origin, link, runtimeVersion, versionsDiffer: !facts.sameVersion };
}
