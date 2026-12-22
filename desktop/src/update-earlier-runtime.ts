/**
 * The offer to restart a runtime of an earlier version, on macOS: a new Jason dragged over the old one replaces the file
 * the old version's runtime was started from and leaves that runtime running in the background, whether or not a window is
 * open. The new version's plugin packages are not placed under it: the earlier runtime may refuse them, and a plugin
 * replaced under it fails until it is restarted. So the machine set-up (`machine-setup.ts`) looks here before it places anything, and where this application's
 * own runtime (`own-runtime.ts`) runs, answers and is of an earlier version than the application, the person is asked:
 *
 * - **Restart** stops that runtime as the window's own update stops it, `jason runtime stop`, on the update's behalf
 *   (`--start-owed`), so the CLI's note that a start is owed stands from the stop until a runtime runs again. The set-up then
 *   runs with no runtime up, and one is started from the carried file. A Desktop that ends in between leaves the note, and
 *   its next start does the rest. The runtime kills no agent's run as it stops: the run goes on and reports to the next
 *   runtime, or, where it ended all the same, as launchd may end what a runtime started at login had started, is tried
 *   again by its lease and heartbeat, and a provider's act whose answer was lost is settled by its operation's own rule
 *   (`docs/work-execution.md`, "Stopping and restarting"), which may leave it to a person. The question says so.
 * - **Later**, a box closed with its window or never shown, a stop that failed and a runtime that stopped answering all hold
 *   the set-up whole: nothing is placed, nothing is recorded as done, and the next start asks again.
 *
 * One that does not answer, and that its run file says is this application's and earlier, holds the set-up too, with nobody
 * asked: it may be running, and would refuse what is placed. Any other runtime changes nothing of a start: a newer one, the
 * same version, none, one started from another file. Every other system replaces the application with the runtime stopped, or, for
 * the deb, offers its restart once the system has updated the package (`updates.ts`).
 */

import { comesBefore } from './host-version.ts';
import { namesCarried, stopOwnRuntime, unansweredWords, whoseRuntime, type OwnRuntimeDeps, type StopOutcome, type Unanswered } from './own-runtime.ts';
import { runtimeVersionIn } from './setup-model.ts';
import { workUnderWay } from './updates.ts';

/**
 * What the look found: this application's own runtime of an earlier version, answering (`earlier`) or, by its run file, one
 * that did not answer (`silent`); another that did not answer; or nothing to ask about.
 */
export type EarlierLook = { kind: 'earlier'; runtime: string } | { kind: 'silent'; runtime: string } | { kind: 'unanswered' } | { kind: 'clear' };

/** The person's answer; `unshown` where there was no window in view to ask on, which holds the set-up as Later does. */
export type RestartAnswer = 'restart' | 'later' | 'unshown';

/** What the machine set-up asks through. */
export interface EarlierRuntimeDoor {
    look(): Promise<EarlierLook>;
    ask(runtime: string): Promise<RestartAnswer>;
    /** Stops the earlier runtime; one restarted by hand meanwhile, which is this version's, is left running (`none`). */
    stop(): Promise<StopOutcome>;
    /** Tells the person why it was not restarted. */
    refused(outcome: { kind: 'failed'; exit: number; demo?: true } | Unanswered): void;
}

/** A version as a person reads it: a build after a plus names the commit. */
const bare = (version: string): string => version.split('+')[0] ?? version;

/** The run file's executable, where it names one. */
function imageIn(text: string): unknown {
    try {
        return (JSON.parse(text) as { installed_image?: unknown } | null)?.installed_image;
    } catch {
        return undefined;
    }
}

/** The runtime this application's own `jason` started, looked at: its version is the one its run file names. */
export async function lookAtRuntime(deps: OwnRuntimeDeps, version: string): Promise<EarlierLook> {
    const { whose, unreadable } = await whoseRuntime(deps);
    if (unreadable) return { kind: 'unanswered' };
    if (whose !== 'ours' && whose !== 'unanswered') return { kind: 'clear' };
    const text = deps.readRunFile() ?? '';
    const runtime = runtimeVersionIn(text);
    const earlier = runtime !== null && comesBefore(runtime, version);
    if (whose === 'ours') return earlier ? { kind: 'earlier', runtime } : { kind: 'clear' };
    return earlier && namesCarried(deps, imageIn(text)) ? { kind: 'silent', runtime } : { kind: 'unanswered' };
}

/** The door on this application's runtime, `version` being the application's; null asks about nothing. */
export function earlierRuntimeDoor(
    deps: OwnRuntimeDeps,
    version: string | null,
    person: { ask(runtime: string, version: string): Promise<RestartAnswer>; refused(why: string): void },
): EarlierRuntimeDoor {
    return {
        look: async () => (version === null ? { kind: 'clear' } : lookAtRuntime(deps, version)),
        ask: async (runtime) => (version === null ? 'later' : person.ask(runtime, version)),
        stop: async () => (version !== null && (await lookAtRuntime(deps, version)).kind === 'clear' ? { kind: 'none' } : stopOwnRuntime(deps, { startOwed: true })),
        refused: (outcome) => person.refused(earlierRuntimeRefusal(outcome)),
    };
}

/** Pure: the question, short, whose default ends nothing; what Later leaves is the page's to say (`docs/desktop.md`, "Updating"). */
export function earlierRuntimeQuestion(runtime: string, version: string): { type: 'question'; message: string; detail: string; buttons: string[]; defaultId: number; cancelId: number } {
    const [from, to] = [bare(runtime), bare(version)];
    return {
        type: 'question',
        message: `Restart Jason’s runtime to finish the update to Jason ${to}?`,
        detail: `Jason’s runtime is still ${from}. Restart stops it and starts it again as ${to}; ${workUnderWay}.`,
        buttons: ['Restart', 'Later'],
        defaultId: 1,
        cancelId: 1,
    };
}

/** What the window says between the old version's page and the new one's, once a held set-up has run under it. */
export const newPageSentence = 'Opening Jason again…';

/** Pure: what the person is told where the runtime did not stop, or did not answer: nothing was placed. */
export function earlierRuntimeRefusal(outcome: { kind: 'failed'; exit: number; demo?: true } | Unanswered): string {
    const left = 'Nothing of the update was set up, and Jason was left as it was.';
    if (outcome.kind === 'unanswered') {
        const { why, next } = unansweredWords(outcome);
        return `Jason’s runtime was not restarted, because ${why}. ${left} ${next} Then open Jason again.`;
    }
    const how = outcome.exit === -1 ? 'jason runtime stop did not finish' : `jason runtime stop exited ${outcome.exit}`;
    return `Jason’s runtime was not restarted, because it did not stop (${how}). ${left} Stop the runtime with jason runtime stop, then open Jason again.`;
}

/** Pure: why no plugin package is placed while the runtime is the earlier version, and what to do: said to the page in the CLI's own error shape. */
export function packagesHeldAnswer(runtime: string | null, version: string): { error: { code: string; message: string; retryable: boolean } } {
    const still = runtime === null ? 'of an earlier version' : bare(runtime);
    return {
        error: {
            code: 'runtime_restart_owed',
            message: `Jason’s runtime is still ${still}, and the plugins this application places are for Jason ${bare(version)}. Choose Restart Jason and Its Runtime to Finish the Update to ${bare(version)} in the desktop's Jason menu, or in the menu of its icon in the tray, then try again.`,
            retryable: true,
        },
    };
}
