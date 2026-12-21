import type { JasonDesktop } from '../platform/desktop';

// Placing, updating and removing a plugin package and reading the catalog are the command line's, not the runtime's
// (`jason plugin install|update|remove|search`), so the page asks the desktop, which runs its own `jason`. The members are
// named here once, by their place on the desktop's seam: a desktop that carries them gets the acts; one that does not
// (an earlier version) gets none, and the page says how to do it from a terminal. Each answers the JSON the command
// printed, whatever it exited with: a body, or the envelope of its refusal.

/** Where each act lives on the desktop's seam: its part, then its member. */
export const packageMembers = {
    install: ['setup', 'installPlugin'],
    update: ['setup', 'updatePlugins'],
    remove: ['setup', 'removePlugin'],
    catalog: ['setup', 'pluginCatalog'],
} as const;

export type PackageAct = keyof typeof packageMembers;

/** A refusal as the command printed it: the Runtime API's own envelope. */
export interface PackageRefusal {
    error: { code: string; message: string };
}

/** One entry of the catalog as `jason plugin search` prints it. */
export interface CatalogEntry {
    id: string;
    name: string;
    /** `ready`, `coming_soon` or `not_installable`. */
    state: string;
    kind: string;
}

/** What `jason plugin search` prints with no words: every entry of the catalog. */
export interface Catalog {
    plugins: CatalogEntry[];
}

/**
 * What a placing, an update or a removal printed, as far as the page reads it: whether the runtime loaded what it left
 * (`activated`; `rejected`, with the reload's refusal in `error`; or `at_next_start`, where no runtime answered), and for
 * an update each package it looked at.
 */
export interface PackageOutcome {
    load?: 'activated' | 'rejected' | 'at_next_start';
    error?: { code: string; message: string };
    plugins?: { id: string; state: 'updated' | 'current' | 'left' | 'failed'; reason: string | null }[];
}

export interface PackageActs {
    install: ((id: string) => Promise<PackageOutcome | PackageRefusal>) | null;
    /** One plugin by its id, or every installed one the release publishes newer when none is given. */
    update: ((id?: string) => Promise<PackageOutcome | PackageRefusal>) | null;
    remove: ((id: string) => Promise<PackageOutcome | PackageRefusal>) | null;
    catalog: (() => Promise<Catalog | PackageRefusal>) | null;
}

function member(
    desktop: JasonDesktop,
    [part, name]: readonly [string, string],
): ((...args: never[]) => unknown) | null {
    const held = (desktop as unknown as Record<string, unknown>)[part];
    if (held === null || typeof held !== 'object') return null;
    const found = (held as Record<string, unknown>)[name];
    return typeof found === 'function' ? (found as (...args: never[]) => unknown).bind(held) : null;
}

/** The package acts this desktop carries; each is null where it carries none. */
export function packageActs(desktop: JasonDesktop): PackageActs {
    const of = <T>(act: PackageAct) => member(desktop, packageMembers[act]) as T | null;
    return {
        install: of<(id: string) => Promise<PackageOutcome | PackageRefusal>>('install'),
        update: of<(id?: string) => Promise<PackageOutcome | PackageRefusal>>('update'),
        remove: of<(id: string) => Promise<PackageOutcome | PackageRefusal>>('remove'),
        catalog: of<() => Promise<Catalog | PackageRefusal>>('catalog'),
    };
}
