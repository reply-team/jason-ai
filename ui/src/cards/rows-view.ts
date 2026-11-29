// The rows of what waits, as Desktop's needs card lists them, shared by the Today and the Needs you cards: each row
// with "Open", which puts a sentence into the composer for the agent to show it whole, and "More in Needs you" for the
// rest. Both are drawn only where the host takes a message. Markup only from the console's tag.
import { act } from '../console/actions';
import { html, type Html } from '../console/html';
import type { WaitingLine } from './today-model';

export function rowsView(
    rows: { shown: WaitingLine[]; rest: number },
    canSend: boolean,
    campaign: { id: string; name: string } | null = null,
    /** Whether "More in Needs you" is offered: not where the card has its own way to the rest (the agent's Review). */
    more = true,
): Html | null {
    const { shown, rest } = rows;
    if (shown.length === 0 && rest === 0) return null;
    return html`<ul class="card-rows card-needs" aria-label="Waiting for your decision">
            ${shown.map(
                (row) =>
                    html`<li class="card-item" data-id="${row.id}">
                        <span class="card-name">${row.name}</span>
                        ${row.question === null ? null : html`<span class="card-question">${row.question}</span>`}
                        ${row.meta.length === 0 ? null : html`<span class="meta card-meta">${row.meta.join(' · ')}</span>`}
                        ${
                            canSend
                                ? html`<button
                                      class="btn sm card-open"
                                      type="button"
                                      ${act('cards.open', row.kind, row.id)}
                                  >
                                      Open
                                  </button>`
                                : null
                        }
                    </li>`,
            )}
        </ul>
        ${rest > 0 && canSend && more ? html`<button class="card-more" type="button" ${campaign === null ? act('cards.more') : act('cards.more', campaign.id, campaign.name)}>More in Needs you</button>` : null}`;
}
