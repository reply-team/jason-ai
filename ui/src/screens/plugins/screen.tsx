import { useEffect } from 'react';
import { Painted } from '../../console/painted';
import { followPlugins, pluginsView, readPlugins } from '../../console/plugins-page';

/**
 * The Plugins page and a plugin's own page, at `#/plugins` and `#/plugins/<id>`: drawn from the console's markup, as the
 * Accounts page draws the provider's card, and read afresh each time it is shown; what it draws beside the plugins is read
 * again after each answer of them, and each time a plugin's own page is shown.
 */
export function PluginsScreen() {
    useEffect(() => {
        void readPlugins();
        return followPlugins();
    }, []);
    return (
        <div className="main single">
            <Painted className="painted plugins-page" view={pluginsView} />
        </div>
    );
}
