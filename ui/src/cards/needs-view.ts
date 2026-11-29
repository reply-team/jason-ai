// The Needs you card's markup: the count line, the one item the call opened whole, read-only, in the look of Desktop's
// waiting cards in a chat (an approval's letter unclamped, its doubts, a question's options with their detail), and the
// rows of the rest. Every word a prospect, a person or an agent wrote goes through the console's html tag. The page
// decides nothing: a line under the item points at the buttons the strip draws under the card.
import { html, type Html } from '../console/html';
import { t } from '../platform/i18n';
import type { NeedsFacts, OpenedApproval, OpenedQuestion } from './answer';
import { countLine, openedLetter, openedQuestion, settledLine } from './needs-model';
import type { View } from './page';
import { rowsView } from './rows-view';
import { waitingRows } from './today-model';

/** A fact as the runtime words it, its quoted names set as code, as Desktop's Needs you sets them. */
const withCode = (fact: string): Html[] =>
    fact.split('`').map((part, at) => (at % 2 === 1 ? html`<code>${part}</code>` : html`${part}`));

function letterView(opened: OpenedApproval, view: View): Html {
    const words = openedLetter(opened, view.now, view.zone, view.wide, view.tall === true);
    const doubts = words.doubts;
    const text = words.lines.length > 0 || words.subject !== null || words.body !== null || words.intent !== null;
    return html`<div
        class="ask waiting-card jcards-item"
        data-id="${opened.id}"
        role="group"
        aria-label="${words.title}"
    >
        <div class="ask-h">
            <span class="b amber">Waiting for you</span> <b>${words.title}</b>
            ${words.who === null ? null : html`<span class="waiting-to">${words.to ? 'to ' : null}${words.who}</span>`}
            ${words.meta.length === 0 ? null : html`<span class="meta">${words.meta.join(' · ')}</span>`}
        </div>
        ${words.why === null ? null : html`<div class="ask-w">${words.why}</div>`}
        ${
            doubts === null
                ? null
                : html`<div class="section send-doubts">
                      <h3>${doubts.heading}</h3>
                      <ul>
                          ${doubts.doubts.map(
                              (doubt) =>
                                  html`<li>
                                      <p>${doubt.said}</p>
                                      ${doubt.note === null ? null : html`<p class="message-text">${doubt.note}</p>`}
                                  </li>`,
                          )}
                      </ul>
                  </div>`
        }
        ${
            // Where the card is taller than the frame, its top says too that the letter goes on.
            view.tall === true && words.body !== null
                ? html`<div class="meta jcards-longer">
                      This letter is longer than what shows here: scroll, or expand it, to read it whole.
                  </div>`
                : null
        }
        ${
            text
                ? html`<div class="jcards-letter">
                      ${words.lines.map(
                          ([label, said]) =>
                              html`<div class="meta jcards-line"><b>${label}</b> <span>${said}</span></div>`,
                      )}
                      ${words.subjectNotSent ? html`<div class="meta waiting-not-sent">${t('follows.subject.not_sent')}</div>` : null}
                      ${words.subject === null ? null : html`<div class="ask-s">${words.subject}</div>`}
                      ${
                          words.body === null
                              ? null
                              : html`<div class="said waiting-body jcards-body">${words.body}</div>
                                    <div class="meta jcards-end">End of the letter.</div>`
                      }
                      ${words.intent === null ? null : html`<div class="waiting-intent">${words.intent}</div>`}
                  </div>`
                : null
        }
        ${
            words.facts.length === 0
                ? null
                : html`<div class="needs-facts">
                      ${words.facts.map((fact) => html`<div class="meta">${withCode(fact)}</div>`)}
                  </div>`
        }
        <div class="ask-w jcards-decide">${words.decide}</div>
    </div>`;
}

function questionView(opened: OpenedQuestion, view: View): Html {
    const words = openedQuestion(opened, view.now, view.wide, view.tall === true);
    return html`<div class="ask q waiting-card jcards-item" data-id="${opened.id}" role="group" aria-label="Question">
        <div class="ask-h">
            <span class="b violet">Question</span>
            ${words.meta.length === 0 ? null : html`<span class="meta">${words.meta.join(' · ')}</span>`}
        </div>
        <div class="ask-s">${words.question}</div>
        ${
            words.options.length === 0
                ? null
                : html`<ul class="jcards-options">
                      ${words.options.map(
                          (option) =>
                              html`<li>
                                  <b>${option.label}</b>
                                  ${option.detail === null ? null : html`<span class="meta">${option.detail}</span>`}
                              </li>`,
                      )}
                  </ul>`
        }
        <div class="ask-w jcards-decide">${words.decide}</div>
    </div>`;
}

export function needsView(facts: NeedsFacts, view: View): Html {
    const line = countLine(facts);
    const settled = settledLine(facts);
    const opened = facts.opened;
    // The opened item is drawn whole above; it is not listed again as a row.
    const rows = facts.rows.filter((row) => row.id !== opened?.id);
    const list = rowsView(
        waitingRows(rows, facts.notShown, view.now, facts.campaign === null, view.wide),
        view.canSend,
        facts.campaign,
    );
    return html`${line === null ? null : html`<div class="card-count-line jcards-lead">${line}</div>`}
    ${settled === null ? null : html`<div class="note card-said" role="status">${settled}</div>`}
    ${opened === null ? null : opened.kind === 'approval' ? letterView(opened, view) : questionView(opened, view)}
    ${list}`;
}
