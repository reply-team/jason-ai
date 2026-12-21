import type { JasonDesktop } from '../platform/desktop';

// Placing, updating and removing a plugin package and reading the catalog are the command line's, not the runtime's
// (`jason plugin install|update|remove|search`), so the page asks the desktop, which runs its own `jason`. The members are
// named here once, by their place on the desktop's seam: a desktop that carries them gets the acts; one that does not
// (an earlier version) gets none, and the page says how to do it from a terminal. Each answers what the command prints.

/** Where each act lives on the desktop's seam: its part, then its member. */
export const packageMembers = {
    install: ['plugins', 'install'],
    update: ['plugins', 'update'],
    remove: ['plugins', 'remove'],
    catalog: ['plugins', 'catalog'],
} as const;

export type PackageAct = keyof typeof packageMembers;

/** One entry of the catalog as `jason plugin search` prints it, with a description where the desktop gives one. */
export interface CatalogEntry {
    id: string;
    name: string;
    /** `ready`, `coming_soon` or `not_installable`. */
    state: string;
    kind: string | null;
    description?: string | null;
}

/** What `jason plugin search` prints: the catalog's entries. */
export interface Catalog {
    plugins: CatalogEntry[];
}

/** What a placing, an update or a removal printed; the page reads only whether the load took it and what it said. */
export interface PackageOutcome {
    load?: string | null;
    error?: { code?: string; message?: string } | null;
}

export interface PackageActs {
    install: ((id: string) => Promise<PackageOutcome>) | null;
    /** One plugin by its id, or every installed one the release publishes newer when none is given. */
    update: ((id?: string) => Promise<PackageOutcome>) | null;
    remove: ((id: string) => Promise<PackageOutcome>) | null;
    catalog: (() => Promise<Catalog>) | null;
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
        install: of<(id: string) => Promise<PackageOutcome>>('install'),
        update: of<(id?: string) => Promise<PackageOutcome>>('update'),
        remove: of<(id: string) => Promise<PackageOutcome>>('remove'),
        catalog: of<() => Promise<Catalog>>('catalog'),
    };
}
