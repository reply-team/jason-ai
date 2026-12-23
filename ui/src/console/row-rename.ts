import { signal } from '@preact/signals-react';
import { ApiError } from '../api/client';
import type { Campaign } from '../api/types';
import { t } from '../platform/i18n';
import { define, parseArgs } from './actions';
import { agentFacts } from './agent-facts';
import { campaigns } from './campaigns';
import { isRefusal, reloadConversations } from './chat';
import { unseen } from './chat-model';
import { changeChat, conversations, here, messageOf } from './state';

// Rename in the row of AGENTS or CHATS: the row's name becomes a field in place. An agent's row renames its campaign
// through `campaign.update`, with the person as actor, and the name the runtime keeps is the one the row, the agent's
// header and the Agents page then show; its folder is where it was. A chat's row renames its conversation through the
// desktop, which refuses in its own words. Enter keeps the name; Escape, and the field losing the focus, keep nothing; a
// refusal is said under the field, which stays open with what was typed. Once Enter has sent the name, the field waits
// for the answer: Escape and a lost focus close nothing, so a refusal is never lost and nothing is kept unseen. It waits
// thirty seconds at most; past that it says Jason did not answer and works again, and an answer that comes later still
// shows a kept name, while a refusal that late is dropped. No chat is shown. One row at a time.

/** The row being renamed: its key, the agent it renames or the conversation, its name before, and what was refused. */
export interface RowRename {
    id: string;
    campaignId: string | null;
    conversationId: string | null;
    was: string;
    said: string | null;
    busy: boolean;
}

export const rowRename = signal<RowRename | null>(null);

/**
 * What the field holds now. Kept beside the signal, not in it, so typing paints nothing again; the field is drawn with it
 * whenever the row is painted.
 */
let typed = '';

/** The text the field is drawn with. */
export const typedName = (): string => typed;

/** The longest name a conversation keeps, as the desktop cuts it: sixty characters, never a character split in two. */
const chatNameLength = 60;

/**
 * The characters a name may not hold and nobody sees, pasted along with it: every control and format character but the
 * two joiners, which some scripts and emoji are written with. The runtime refuses a name for one, so it is dropped here.
 */
const hiddenInName = /(?![\u200C\u200D])[\p{Cc}\p{Cf}]/gu;

/** The row of a key, where it is drawn. */
function rowOf(id: string): HTMLElement | undefined {
    const rows = document.querySelectorAll<HTMLElement>('.side .recent-row');
    return [...rows].find((each) => parseArgs(each.dataset['args'])[0] === id);
}

/** The field, where it is drawn. */
const fieldOf = (): HTMLInputElement | null => document.querySelector<HTMLInputElement>('.side .rrename');

/** Opens the row's field with its name selected, so typing replaces it. */
export function beginRowRename(row: {
    id: string;
    title: string;
    campaignId: string | null;
    conversationId: string | null;
}): void {
    typed = row.title;
    rowRename.value = {
        id: row.id,
        campaignId: row.campaignId,
        conversationId: row.conversationId,
        was: row.title,
        said: null,
        busy: false,
    };
    const field = fieldOf();
    field?.focus();
    field?.select();
}

/** How long the row waits for its rename's answer before it says that none came. */
const answerWaitMs = 30_000;

/** The rename sent last: an answer to an earlier one, or to one given up on, decides nothing in the field. */
let attempt = 0;

/** Whether the focus is where the field left it: on the field, or on nothing, so it may be given to the row or field. */
function focusUnmoved(): boolean {
    const active = document.activeElement;
    return active === null || active === document.body || active === fieldOf();
}

/** Closes the field and keeps nothing; the row takes the focus back where `focus` asks it. */
function close(focus: boolean): void {
    const at = rowRename.value;
    if (at === null) return;
    rowRename.value = null;
    if (focus) rowOf(at.id)?.focus();
}

/**
 * Says a refusal under the field of the row, if that row's field is still open; a field whose row is no longer drawn
 * closes instead, saying it nowhere. The same words said again are cleared first, so they are announced again.
 */
function refused(id: string, said: string): void {
    const at = rowRename.value;
    if (at === null || at.id !== id) return;
    if (fieldOf() === null) {
        rowRename.value = null;
        return;
    }
    const focus = focusUnmoved();
    if (at.said === said) {
        rowRename.value = { ...at, said: null, busy: false };
        setTimeout(() => {
            const now = rowRename.value;
            if (now !== null && now.id === id && now.said === null && !now.busy) rowRename.value = { ...now, said };
        }, 0);
    } else rowRename.value = { ...at, said, busy: false };
    // The field takes the focus back unless the person has put it somewhere else meanwhile.
    if (focus) fieldOf()?.focus();
}

/** The answer of `asked`, or 'late' once the row has waited for it as long as it waits. */
function inTime<T>(asked: Promise<T>): Promise<T | 'late'> {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const late = new Promise<'late'>((resolve) => (timer = setTimeout(() => resolve('late'), answerWaitMs)));
    return Promise.race([asked, late]).finally(() => clearTimeout(timer));
}

/**
 * The runtime's refusal of a name: one longer than it keeps, and one it finds nothing to see in, by the field and code
 * its details name, in a person's sentence; any other refusal in the runtime's own words.
 */
function refusalOfName(error: unknown): string {
    const codes = error instanceof ApiError ? error.details?.filter((each) => each.field === 'name') : undefined;
    if (codes?.some((each) => each.code === 'too_long')) return t('side.rename.tooLong');
    if (codes?.some((each) => each.code === 'required')) return t('side.rename.empty');
    return messageOf(error);
}

/** Sends the name: what was kept, or the words of a refusal. */
async function rename(at: RowRename, name: string): Promise<{ kept: () => void } | { refused: string }> {
    if (at.campaignId !== null) {
        const id = at.campaignId;
        try {
            const answer = await here().api.call<Campaign>('campaign.update', { campaign_id: id, name }, 'write');
            // The name the runtime keeps is shown at once wherever the console holds the agent; the journal's line has the
            // list read again in its turn.
            return {
                kept: () => {
                    campaigns.value = campaigns.value.map((each) =>
                        each.id === id ? { ...each, name: answer.name } : each,
                    );
                    const facts = agentFacts.value[id];
                    if (facts !== undefined)
                        agentFacts.value = {
                            ...agentFacts.value,
                            [id]: { ...facts, campaign: { ...facts.campaign, ...answer } },
                        };
                },
            };
        } catch (error) {
            return { refused: refusalOfName(error) };
        }
    }
    const id = at.conversationId;
    if (id === null) return { kept: () => {} };
    try {
        const answer = await here().desktop.chat.rename(id, typed);
        if (isRefusal(answer)) return { refused: answer.refused };
        return {
            kept: () => {
                changeChat(id, (chat) => ({ ...chat, title: answer.title }));
                conversations.value = conversations.value.map((each) =>
                    each.id === id ? { ...each, title: answer.title } : each,
                );
                void reloadConversations();
            },
        };
    } catch (error) {
        return { refused: messageOf(error) };
    }
}

/** Keeps the name typed: no request where it is unchanged, a refusal said in the row, and on success the row closes. */
async function keep(): Promise<void> {
    const at = rowRename.value;
    if (at === null || at.busy) return;
    const name = typed.replace(hiddenInName, '').trim();
    if (typed === at.was || name === at.was.trim()) return close(true);
    if (name.replace(unseen, '').trim() === '') return refused(at.id, t('side.rename.empty'));
    const mine = ++attempt;
    rowRename.value = { ...at, said: null, busy: true };
    const asked = rename(at, name);
    const first = await inTime(asked);
    const answer = first === 'late' ? null : first;
    if (answer === null) {
        if (mine === attempt) refused(at.id, t('side.rename.noAnswer'));
        // A late answer still shows a name that was kept; a refusal that late is dropped.
        const later = await asked;
        if ('kept' in later) {
            later.kept();
            const now = rowRename.value;
            if (mine === attempt && now !== null && now.id === at.id && !now.busy) close(focusUnmoved());
        }
        return;
    }
    if (mine !== attempt) return;
    if ('refused' in answer) return refused(at.id, answer.refused);
    answer.kept();
    // The row takes the focus only where the person has not put it somewhere else meanwhile.
    if (rowRename.value?.id === at.id) close(focusUnmoved());
}

define('side.renameType', (_args, element) => {
    if (!(element instanceof HTMLInputElement)) return;
    const at = rowRename.value;
    // A conversation's name is cut where the desktop would cut it, so the field never holds more than is kept.
    if (at !== null && at.campaignId === null) {
        const cut = Array.from(element.value).slice(0, chatNameLength).join('');
        if (cut !== element.value) element.value = cut;
    }
    typed = element.value;
});
/** Closes a row's field that is no longer drawn, as a row's menu goes with its row; a request in flight is let answer. */
export function dropUndrawnRename(drawn: (id: string) => boolean): void {
    const at = rowRename.value;
    if (at !== null && !at.busy && !drawn(at.id)) rowRename.value = null;
}

// The field's keys are its own: Enter and Escape go no further, so a narrow window's drawer stays open around it.
define('side.renameKeep', (_args, _element, event) => {
    event.stopPropagation();
    void keep();
});
define('side.renameDrop', (_args, _element, event) => {
    event.stopPropagation();
    if (rowRename.value?.busy) return;
    close(true);
});
define('side.renameBlur', () => {
    // Losing the focus keeps nothing, as Escape does; a field painted again keeps its focus and stays open, and a field
    // whose request is in flight waits for its answer.
    setTimeout(() => {
        if (rowRename.value?.busy) return;
        const active = document.activeElement;
        if (active instanceof HTMLElement && active.classList.contains('rrename')) return;
        close(false);
    }, 0);
});
