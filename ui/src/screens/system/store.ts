import { signal } from '@preact/signals-react';
import { ApiError, Unpaired, type Api } from '../../api/client';
import type { Plugin, Routes, UiTokens } from '../../api/types';
import * as shell from '../../shell/shell';

/** Whether the page has read what it lists: `system.info` is the shell's, and may be held before that. */
export const loaded = signal(false);
export const plugins = signal<Plugin[]>([]);
export const routes = signal<Routes | null>(null);
export const tokens = signal<UiTokens | null>(null);
export const failure = signal<string | null>(null);
export const refreshing = signal(false);

function fail(error: unknown): void {
    shell.failed(error);
    if (!(error instanceof Unpaired)) failure.value = error instanceof ApiError ? error.message : String(error);
}

/** plugin.list answers a page of plugins under `plugins`; the exact shape is the runtime's and only the list is read. */
function pluginsOf(answer: unknown): Plugin[] {
    const list = (answer as { plugins?: unknown }).plugins;
    return Array.isArray(list) ? (list as Plugin[]) : [];
}

export async function load(api: Api): Promise<void> {
    failure.value = null;
    try {
        const [, p, r, t] = await Promise.all([
            shell.read(api),
            api.call<unknown>('plugin.list'),
            api.call<Routes>('route.list'),
            api.call<UiTokens>('ui.tokens'),
        ]);
        plugins.value = pluginsOf(p);
        routes.value = r;
        tokens.value = t;
        loaded.value = true;
    } catch (error) {
        fail(error);
    }
}

/** Everything read again, the button turning for at least half a second. */
export async function refresh(api: Api): Promise<void> {
    refreshing.value = true;
    try {
        await Promise.all([load(api), new Promise((resolve) => setTimeout(resolve, 500))]);
    } finally {
        refreshing.value = false;
    }
}

/** Every paired browser but this one, one revoke each; then the list as the runtime now has it. */
export async function revokeOthers(api: Api, mine: string | null): Promise<void> {
    try {
        for (const token of (tokens.value?.items ?? []).filter((t) => t.id !== mine)) {
            await api.call('ui.revoke', { token_id: token.id });
        }
        tokens.value = await api.call<UiTokens>('ui.tokens');
    } catch (error) {
        fail(error);
    }
}

export async function revoke(api: Api, tokenId: string): Promise<void> {
    try {
        await api.call('ui.revoke', { token_id: tokenId });
        tokens.value = await api.call<UiTokens>('ui.tokens');
    } catch (error) {
        fail(error);
    }
}
