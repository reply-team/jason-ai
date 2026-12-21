import type { UiPlugin } from '../platform/plugin';
import { accountsPlugin } from './accounts';
import { attentionPlugin } from './attention';
import { campaignsPlugin } from './campaigns';
import { chatPlugin } from './chat';
import { peoplePlugin } from './people';
import { pluginsPlugin } from './plugins';
import { performancePlugin } from './performance';
import { settingsPlugin } from './settings';
import { systemPlugin } from './system';
import { workItemsPlugin } from './workitems';

/** The harness's screens, in both shells: taking a row away takes the screen away, and nothing else changes. */
export const screenPlugins: readonly UiPlugin[] = [
    attentionPlugin,
    performancePlugin,
    campaignsPlugin,
    workItemsPlugin,
    peoplePlugin,
    systemPlugin,
    accountsPlugin,
    pluginsPlugin,
    settingsPlugin,
];

/** The screens, and the Chat row. */
export const browserPlugins: readonly UiPlugin[] = [chatPlugin, ...screenPlugins];
