/**
 * The restart re-pair. The window was paired with one runtime, the one the run file named when it loaded. When the run
 * file names another (the runtime restarted on another port, or as another process on the same one), the page's pairing
 * is the old runtime's, so the window asks `jason ui pair` for a new link and loads it. While no run file
 * names a runtime the window waits; nothing here starts one. The IPC check needs nothing from here: it reads the run
 * file on every call, so a page at an origin the run file no longer names is refused at once.
 */

import type { Cli } from './cli.ts';
import { pairingLink, runtimeOrigin } from './descriptor.ts';
import type { Logger } from './log.ts';

export interface RunIdentity {
    origin: string;
    pid: number | null;
}

/** Which runtime the run file names: its loopback origin and its process id. The token is never read. */
export function runIdentity(text: string | null): RunIdentity | null {
    if (text === null) return null;
    const origin = runtimeOrigin(text);
    if (origin === null) return null;
    const pid = (JSON.parse(text) as { pid?: unknown }).pid;
    return { origin, pid: typeof pid === 'number' && Number.isInteger(pid) ? pid : null };
}

const sameRuntime = (a: RunIdentity, b: RunIdentity) => a.origin === b.origin && a.pid === b.pid;

/** How often the run file is looked at, and how long a failed pairing waits before it is tried again. */
export const repairCadenceMs = 2_000;
export const retryAfterFailureMs = 30_000;

export type Look = 'same' | 'gone' | 'repaired' | 'failed' | 'waiting' | 'busy';

export interface RepairDeps {
    readRunFile(): string | null;
    cli: Cli;
    /** Loads the new link into the window. */
    load(link: string): Promise<void>;
    /** Leaves the runtime's page for one of the window's own, before a link is loaded anew (`loadAnew`). */
    leave?(): Promise<void>;
    log: Logger;
    clock?: () => number;
    /** Told of every pairing that succeeded, the menu's Reload's included. */
    paired?(): void;
}

/**
 * Runs `begin` once, at the first pairing that succeeds: the start's own, or, after a start that failed, the first
 * Reload or look that pairs. The tray's count and the re-pair loop begin there, and only there.
 */
export function atFirstPairing(begin: () => void): () => void {
    let begun = false;
    return () => {
        if (begun) return;
        begun = true;
        begin();
    };
}

export class Repairer {
    private readonly deps: RepairDeps;
    private readonly clock: () => number;
    private paired: RunIdentity | null = null;
    private gone = false;
    private busy = false;
    private under: Promise<unknown> = Promise.resolve();
    private failedAt: number | null = null;
    private handle: NodeJS.Timeout | null = null;

    constructor(deps: RepairDeps) {
        this.deps = deps;
        this.clock = deps.clock ?? Date.now;
    }

    /** The runtime the window was paired with when it first loaded, from the run file read then. */
    pairedWith(runFile: string | null): void {
        this.paired = runIdentity(runFile);
    }

    /** One look at the run file, pairing again when it names another runtime than the window's. */
    async check(): Promise<Look> {
        if (this.busy) return 'busy';
        const now = runIdentity(this.deps.readRunFile());
        if (now === null) {
            if (!this.gone) this.deps.log.info('runtime_gone', {});
            this.gone = true;
            return 'gone';
        }
        this.gone = false;
        if (this.paired !== null && sameRuntime(this.paired, now)) {
            this.failedAt = null;
            return 'same';
        }
        if (this.failedAt !== null && this.clock() - this.failedAt < retryAfterFailureMs) return 'waiting';
        return this.pair(now);
    }

    /** Pairs again with the runtime the run file names now, whether or not it changed: the menu's Reload. */
    async reload(): Promise<Look> {
        if (this.busy) return 'busy';
        const now = runIdentity(this.deps.readRunFile());
        return now === null ? 'gone' : this.pair(now);
    }

    /**
     * Pairs again and loads the page anew, for a page replaced on disk under the window: a pairing link differs from the open
     * page after its # alone, so on the same port it loads nothing by itself. The page is left only once there is a link to go
     * to; a load that then fails is tried again on a later look. A pairing under way ends first.
     */
    async loadAnew(): Promise<Look> {
        await this.under;
        if (this.busy) return 'busy';
        const now = runIdentity(this.deps.readRunFile());
        return now === null ? 'gone' : this.pair(now, true);
    }

    private pair(now: RunIdentity, anew = false): Promise<Look> {
        const under = this.pairing(now, anew);
        this.under = under.catch(() => undefined);
        return under;
    }

    private async pairing(now: RunIdentity, anew: boolean): Promise<Look> {
        this.busy = true;
        try {
            const pair = await this.deps.cli.run(['ui', 'pair']);
            const link = pair.exit === 0 ? pairingLink(pair.stdout, now.origin) : null;
            if (link === null) return this.failed(now, pair.exit);
            try {
                if (anew) await this.deps.leave?.();
                await this.deps.load(link);
            } catch {
                if (anew) this.paired = null;
                // The navigation failed (the runtime went between the run file and the load): the window keeps what it
                // shows, and the pairing waits half a minute like one the CLI refused. -1 is the start's own word for
                // a load that failed.
                return this.failed(now, -1);
            }
            this.deps.log.info('window_repaired', { From: this.paired?.origin ?? 'none', Origin: now.origin });
            this.paired = now;
            this.failedAt = null;
            this.deps.paired?.();
            return 'repaired';
        } finally {
            this.busy = false;
        }
    }

    private failed(now: RunIdentity, exit: number): Look {
        this.failedAt = this.clock();
        this.deps.log.warn('repair_failed', { Origin: now.origin, Exit: exit });
        return 'failed';
    }

    /** Looks at the run file on the cadence until stopped. */
    start(): void {
        if (this.handle !== null) return;
        const next = () => {
            this.handle = setTimeout(() => {
                void this.check().finally(() => {
                    if (this.handle !== null) next();
                });
            }, repairCadenceMs);
        };
        next();
    }

    stop(): void {
        if (this.handle !== null) clearTimeout(this.handle);
        this.handle = null;
    }
}
