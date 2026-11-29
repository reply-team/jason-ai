// The card's markup, from its answer alone: pure, so a Node test reads what a prospect's or an agent's text becomes.
// Made only with the console's `html` tag, which escapes every value it interpolates, and painted by its `paint`; the
// classes are Desktop's own (its chat cards' frame and rows, its Dashboard's tiles and trends), so the card is drawn by
// the console's stylesheet and looks as Desktop's cards do. The page performs no act: its buttons put a sentence into
// the composer or move the page into the pane.
import { act } from '../console/actions';
import { asOf } from '../console/card-model';
import { html, type Html } from '../console/html';
import { t } from '../platform/i18n';
import type { Answer, CardName, Refusal, TodayFacts } from './answer';
import { headline, sparkline, todayTiles, waitingRows, type TodayTile } from './today-model';

/** What the page draws from: the answer once it came, or what stands in for it, and where it is drawn. */
export interface View {
    answer: Answer | null;
    /** What the host said instead of an answer: an error result's text, or why the call was cancelled. */
    failure: Refusal | null;
    /** In the pane on the right, with more room. */
    wide: boolean;
    /** Whether the host lets the page move into the pane. */
    canExpand: boolean;
    /** Whether the host takes a message into its composer: the buttons that only put a sentence there need it. */
    canSend: boolean;
    now: number;
    zone: string;
}

/** Each card's header, in the words of Desktop's own card of that kind. */
const heads: Readonly<Record<CardName, string>> = {
    today: 'Today',
    agent: 'Agent',
    needs: 'Waiting for your decision',
    start: 'Start',
};

const sparkWidth = 64;
const sparkHeight = 24;

function spark(tile: TodayTile): Html | null {
    const points = tile.series === null ? null : sparkline(tile.series, sparkWidth, sparkHeight);
    return points === null
        ? null
        : html`<svg
              class="jcards-spark"
              width="${sparkWidth}"
              height="${sparkHeight}"
              viewBox="0 0 ${sparkWidth} ${sparkHeight}"
              role="img"
              aria-label="${tile.label} by day"
          >
              <polyline points="${points}" />
          </svg>`;
}

/** One tile, as the Dashboard draws it, with its sparkline beside the number. */
function tileView(tile: TodayTile): Html {
    const number =
        tile.value === null
            ? html`<b class="dash-none" aria-label="${tile.none ?? t('dash.tile.none')}">${t('dash.dash')}</b>`
            : html`<b>${tile.value}</b>`;
    const trend =
        tile.trend === undefined || tile.trend === null
            ? null
            : html`<span class="dash-trend ${tile.trend.tone}" title="${t('dash.trend.hint')}"
                  >${tile.trend.text}</span
              >`;
    const sub = tile.value === null ? (tile.sub ?? t('dash.tile.none')) : tile.sub;
    return html`<div
        class="dash-tile"
        data-tile="${tile.label}"
        ${tile.hint === undefined ? null : html`title="${tile.hint}"`}
    >
        <span class="label">${tile.label}</span>
        <div class="jcards-n"><span>${number}${trend}</span>${spark(tile)}</div>
        ${sub === null ? null : html`<span class="rel">${sub}</span>`}
    </div>`;
}

function waiting(facts: TodayFacts, now: number, canSend: boolean): Html | null {
    const { shown, rest } = waitingRows(facts.waiting, facts.waitingMore, now);
    if (shown.length === 0 && rest === 0) return null;
    return html`<div class="card-lab">Waiting for your decision</div>
        <ul class="card-rows card-needs" aria-label="Waiting for your decision">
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
        ${rest > 0 && canSend ? html`<button class="card-more" type="button" ${act('cards.more')}>More in Needs you</button>` : null}`;
}

function today(facts: TodayFacts, view: View): Html {
    const lead = headline(facts);
    return html`${lead === null ? null : html`<p class="jcards-lead">${lead}</p>`}
        <div class="dash-tiles jcards-tiles${view.wide ? ' wide' : ''}" role="group" aria-label="${t('dash.tiles')}">
            ${todayTiles(facts, view.wide).map(tileView)}
        </div>
        ${waiting(facts, view.now, view.canSend)}`;
}

/** A refusal, as Desktop's cards say one: the runtime's code, then its words. */
export const refusalView = (said: Refusal): Html =>
    html`<div class="note am card-said" role="alert">
        ${said.code === null ? null : html`<code>${said.code}</code> `}${said.message}
    </div>`;

function body(answer: Answer, view: View): Html {
    if (answer.error !== null) return refusalView(answer.error);
    // The other cards are drawn by the units that build them; until then each shows its answer's summary.
    return answer.card === 'today' ? today(answer.today, view) : html`<p class="jcards-lead">${answer.summary}</p>`;
}

/** The whole page: the card's frame, with Jason's mark, its header, "As of" and "Expand", and its body. */
export function pageView(view: View): Html {
    const { answer, failure } = view;
    const head = answer === null ? 'Jason' : heads[answer.card];
    const at = answer?.asOf ? Date.parse(answer.asOf) : Number.NaN;
    const expand =
        // Only a card with facts to spread out moves into the pane; a refusal or a read under way stays where it is.
        view.canExpand && !view.wide && failure === null && answer !== null && answer.error === null
            ? html`<button class="btn sm ghost card-read" type="button" ${act('cards.expand')}>Expand</button>`
            : null;
    return html`<div class="ask chat-card chat-data jcards-card" role="group" aria-label="${head}">
        <div class="ask-h card-top">
            <span class="jcards-mark" aria-hidden="true"></span>
            <span class="card-head">${head}</span>
            ${Number.isNaN(at) ? null : html`<span class="meta card-asof">${asOf(at, view.zone)}</span>`} ${expand}
        </div>
        ${
            failure !== null
                ? refusalView(failure)
                : answer === null
                  ? html`<div class="card-reading" role="status">Reading...</div>`
                  : body(answer, view)
        }
    </div>`;
}
