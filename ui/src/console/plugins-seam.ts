import type {
    DesktopCliRefusal,
    DesktopPluginCatalog,
    DesktopPluginInstalled,
    DesktopPluginRemoved,
    DesktopPluginsUpdated,
    JasonDesktop,
} from '../platform/desktop';

// Placing, updating and removing a plugin package and reading the catalog are the command line's, not the runtime's
// (`jason plugin install|update|remove|search`), so the page asks the desktop, which runs its own `jason`. A desktop that
// carries these members gets the acts; one that does not (an earlier version) gets none, and the page says how to do it
// from a terminal. Each answers the JSON the command printed, whatever it exited with: a body, or the envelope of its
// refusal.

/** The catalog as `jason plugin search` prints it with no words. */
export type Catalog = DesktopPluginCatalog;

/** What a placing, an update or a removal printed: a body, or the envelope of a refusal. */
export type PackageOutcome = DesktopPluginInstalled | DesktopPluginsUpdated | DesktopPluginRemoved | DesktopCliRefusal;

export interface PackageActs {
    install: ((id: string) => Promise<DesktopPluginInstalled | DesktopCliRefusal>) | null;
    /** One plugin by its id, or every installed one the release publishes newer when none is given. */
    update: ((id?: string) => Promise<DesktopPluginsUpdated | DesktopCliRefusal>) | null;
    remove: ((id: string) => Promise<DesktopPluginRemoved | DesktopCliRefusal>) | null;
    catalog: (() => Promise<DesktopPluginCatalog | DesktopCliRefusal>) | null;
}

/** The package acts this desktop carries; each is null where it carries none, as a desktop older than them does. */
export function packageActs(desktop: JasonDesktop): PackageActs {
    const setup = desktop.setup as Partial<JasonDesktop['setup']> | undefined;
    const bound = <K extends 'installPlugin' | 'updatePlugins' | 'removePlugin' | 'pluginCatalog'>(name: K) => {
        const member = setup?.[name];
        return typeof member === 'function' ? (member.bind(setup) as JasonDesktop['setup'][K]) : null;
    };
    return {
        install: bound('installPlugin'),
        update: bound('updatePlugins'),
        remove: bound('removePlugin'),
        catalog: bound('pluginCatalog'),
    };
}
