import { signal } from '@preact/signals-react';
import { ApiError, Unpaired, type Api } from '../api/client';
import { session } from '../api/session';
import type { NotificationsInfo, SystemInfo } from '../api/types';

export const info = signal<SystemInfo | null>(null);

/**
 * Whether the runtime answers, by the last word on it, whoever heard it: a call of this page answered or not, or, in the
 * console, the journal's stream open or closed. While it is false, `info` is the last answer it gave.
 */
export const answering = signal(true);

/** What a call that failed says of the runtime: a refusal is an answer, and an unpaired one ends the session. */
export function failed(error: unknown): void {
    answering.value = error instanceof Unpaired || error instanceof ApiError;
    if (error instanceof Unpaired) session.clear();
}

/** Whether a focus read is going, so a focus while one is under way asks nothing more. */
let reading = false;

/** Bumped by every patch of the answer the page makes from another operation's answer, so an older read is dropped. */
let patched = 0;

/**
 * Puts the notification channels an operation answered into the page's `system.info`, as `notification.enable` and
 * `notification.disable` answer them. A focus read that began before it and ends after it is dropped.
 */
export function patchNotifications(notifications: NotificationsInfo | null): void {
    patched += 1;
    if (info.value) info.value = { ...info.value, notifications };
}

/**
 * The window took the focus back: read `system.info` again, so what the page shows of the runtime, its notification
 * channels among it, is the runtime's answer now and not the one the window opened with. One read at a time; the read is
 * the runtime's own report, a loopback call, so no spacing is kept; it reads as `load` does.
 */
export async function reloadOnFocus(api: Api): Promise<void> {
    if (reading) return;
    reading = true;
    try {
        await load(api);
    } finally {
        reading = false;
    }
}

/**
 * Reads `system.info` for a page that is shown, nobody having asked: the answer is kept only where what `shown` takes of
 * it is not what the page holds, or another start of the runtime gave it, so nothing is drawn again for an answer that
 * changes nothing there. It fails as `load` does, and is dropped where a switch's answer overtook it.
 */
export async function loadQuietly(api: Api, shown: (of: SystemInfo) => unknown): Promise<void> {
    const differs = (held: SystemInfo | null, answer: SystemInfo) =>
        held === null ||
        held.instance_id !== answer.instance_id ||
        JSON.stringify(shown(held)) !== JSON.stringify(shown(answer));
    await read(api, differs).catch(() => undefined);
}

/**
 * Reads `system.info` into the page. A read that fails keeps the last answer, so the page keeps what it shows; an unpaired
 * one ends the session. A read a switch's answer overtook (`patchNotifications`) is dropped.
 */
export async function load(api: Api): Promise<void> {
    await read(api).catch(() => undefined);
}

/** The one read of `system.info` into the page, as `load` says it, for a caller that has a failure of its own to show. */
export async function read(
    api: Api,
    kept: (held: SystemInfo | null, answer: SystemInfo) => boolean = () => true,
): Promise<void> {
    const began = patched;
    try {
        const answer = await api.call<SystemInfo>('system.info');
        answering.value = true;
        if (patched === began && kept(info.value, answer)) info.value = answer;
    } catch (error) {
        failed(error);
        throw error;
    }
}
