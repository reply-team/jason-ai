import { signal } from '@preact/signals-react';
import type { JasonDesktop } from '../platform/desktop';
import { t } from '../platform/i18n';
import { earlier } from '../platform/window-desktop';
import { act, define } from './actions';
import { openedHere } from './box-focus';
import { startChat } from './chat';
import { html, type Html } from './html';
import { svg } from './icons';
import { here } from './state';

// The Plugins page's way to a chat that finds a plugin: a button that begins a new chat about no campaign with the
// desktop's word `plugin`, whose header tells the AI it was begun to find a plugin and names the skill that offers one.
// The empty chat draws its opening line itself (`chat.tsx`); nothing is sent as the person's. A desktop of an earlier
// version takes `start` alone and would make a plain chat of it, so the button is drawn only where the seam's `begins`
// names the word.

/** Whether a press is opening the chat now: a second press meanwhile opens no second one. */
const opening = signal(false);

/** Whether this desktop begins a chat to find a plugin: its seam lists the word, which an earlier one has no list for. */
export function beginsForPlugin(desktop: JasonDesktop): boolean {
    const chat: Partial<JasonDesktop['chat']> | undefined = earlier(desktop).chat;
    return Array.isArray(chat?.begins) && chat.begins.includes('plugin');
}

/** The button and its line, for the Plugins page's header; nothing where the desktop cannot begin such a chat. */
export function pluginChatOffer(): Html | null {
    if (!beginsForPlugin(here().desktop)) return null;
    return html`<div class="pl-chat">
        <button class="btn" type="button" ${opening.value ? html`disabled` : null} ${act('plugins.chat')}>
            ${svg('chat')}${t('plugins.chat.act')}
        </button>
        <p>${t('plugins.chat.line')}</p>
    </div>`;
}

/** Makes the chat and shows it, its box given the focus the press had; a refused one is said in the sidebar. */
async function openPluginChat(): Promise<void> {
    if (opening.value) return;
    const opened = openedHere();
    opening.value = true;
    try {
        const id = await startChat(undefined, 'plugin');
        if (id !== null) here().dock.showChat(id, opened);
    } finally {
        opening.value = false;
    }
}

define('plugins.chat', () => void openPluginChat());
