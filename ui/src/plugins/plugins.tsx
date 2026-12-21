import { t } from '../platform/i18n';
import type { UiPlugin } from '../platform/plugin';
import { href } from '../router';
import { PluginsScreen } from '../screens/plugins/screen';

export const pluginsPlugin: UiPlugin = {
    id: 'plugins',
    setup({ register }) {
        register('screen', {
            id: 'plugins',
            label: () => t('nav.plugins'),
            order: 75,
            href: () => href({ screen: 'plugins' }),
            component: PluginsScreen,
        });
    },
};
