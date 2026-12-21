import type {
    DesktopCliRefusal,
    DesktopPluginCatalog,
    DesktopPluginInfo,
    DesktopPluginInstalled,
    DesktopPluginRemoved,
    DesktopPluginsUpdated,
    JasonDesktop,
} from '../platform/desktop';
import { earlier } from '../platform/window-desktop';

// Placing, updating and removing a plugin package and reading the catalog are the command line's, not the runtime's
// (`jason plugin install|update|remove|search|info`), so the page asks the desktop, which runs its own `jason`: the
// members `setup.installPlugin`, `updatePlugins`, `removePlugin`, `pluginCatalog` and `pluginInfo` of its seam. A desktop
// of an earlier version carries none of them, and the page then says how to do it from a terminal. Each answers what the
// command printed, a body or the envelope of its refusal, whatever it exited with.

export interface PackageActs {
    install: ((id: string) => Promise<DesktopPluginInstalled | DesktopCliRefusal>) | null;
    /** One plugin by its id, or every installed one the release publishes newer when none is given. */
    update: ((id?: string) => Promise<DesktopPluginsUpdated | DesktopCliRefusal>) | null;
    remove: ((id: string) => Promise<DesktopPluginRemoved | DesktopCliRefusal>) | null;
    catalog: (() => Promise<DesktopPluginCatalog | DesktopCliRefusal>) | null;
    info: ((id: string) => Promise<DesktopPluginInfo | DesktopCliRefusal>) | null;
}

/** The package acts and catalog reads this desktop carries; each is null where it carries none. */
export function packageActs(desktop: JasonDesktop): PackageActs {
    const setup = earlier(desktop).setup;
    if (setup === undefined) return { install: null, update: null, remove: null, catalog: null, info: null };
    return {
        install: typeof setup.installPlugin === 'function' ? (id) => setup.installPlugin(id) : null,
        update:
            typeof setup.updatePlugins === 'function'
                ? (id) => (id === undefined ? setup.updatePlugins() : setup.updatePlugins(id))
                : null,
        remove: typeof setup.removePlugin === 'function' ? (id) => setup.removePlugin(id) : null,
        catalog: typeof setup.pluginCatalog === 'function' ? () => setup.pluginCatalog() : null,
        info: typeof setup.pluginInfo === 'function' ? (id) => setup.pluginInfo(id) : null,
    };
}

/** Whether what a command printed is the envelope of its refusal. */
export const refused = (answer: object): answer is DesktopCliRefusal =>
    'error' in answer && !('id' in answer) && !('plugins' in answer);
