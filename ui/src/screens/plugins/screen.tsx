import { useEffect } from 'react';
import { Painted } from '../../console/painted';
import { pluginsView, readPlugins } from '../../console/plugins-page';

/**
 * The Plugins page and a plugin's own page, at `#/plugins` and `#/plugins/<id>`: drawn from the console's markup, as the
 * Accounts page draws the provider's card, and read afresh each time it is shown.
 */
export function PluginsScreen() {
    useEffect(() => {
        void readPlugins();
    }, []);
    return (
        <div className="main single">
            <Painted className="painted plugins-page" view={pluginsView} />
        </div>
    );
}
