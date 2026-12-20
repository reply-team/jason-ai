// The card's markup, from its answer alone: pure, so a Node test reads what a prospect's or an agent's text becomes.
// Made only with the console's `html` tag, which escapes every value it interpolates, and painted by its `paint`; the
// classes are Desktop's own (its chat cards' frame and rows, its Dashboard's tiles and trends), so the card is drawn by
// the console's stylesheet and looks as Desktop's cards do. The page performs no act: its buttons put a sentence into
// the composer or move the page into the pane.
import { act } from '../console/actions';
import { asOf } from '../console/card-model';
import { html, type Html } from '../console/html';
import { t } from '../platform/i18n';
import { agentReport, agentTitle, type AgentCount } from './agent-model';
import {
    agentsFilters,
    agentsHead,
    agentsLines,
    agentsShown,
    agentsWindow,
    filterOf,
    type AgentsLine,
} from './agents-model';
import type { AgentFacts, AgentsFacts, Answer, CardName, Refusal, StartFacts, TodayFacts } from './answer';
import { needsHead } from './needs-model';
import { needsView } from './needs-view';
import { pluginsView, pluginView } from './plugins-view';
import { rowsView } from './rows-view';
import {
    accountsView,
    createsNothing,
    goOf,
    isStartable,
    modesOf,
    planRows,
    readyFacts,
    recordLines,
    sendingAccounts,
    sendingView,
    showsProposal,
    type SendingLine,
} from './start-model';
import {
    headline,
    recentRows,
    sparkline,
    todayTiles,
    waitingRows,
    type TodayTile,
    type WaitingLine,
} from './today-model';
import { isId } from './press';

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
    /** The host refused the last press, or answered it as an error: nothing was put into the composer. */
    refused?: boolean;
    /** The host names a height limit and the card is taller: the line under an opened item says to read it whole. */
    tall?: boolean;
    /** The Agents card's filter the person chose inside the card; null for the one the card was asked for. */
    filter?: string | null;
    /** The agents whose report the result carried, which Open on a row shows inside the card. */
    carried?: ReadonlySet<string>;
    /** The host runs the server's tools for the page: Open asks for a fresh report of any agent. */
    serverTools?: boolean;
    /** The Agents card can be shown inside the card: a report draws "All agents". */
    canList?: boolean;
    /** The report on screen is the one the list carried: the moment the list was read, said in place of "As of". */
    asOfList?: string | null;
}

/** Each card's header, in the words of Desktop's own card of that kind. */
const heads: Readonly<Record<CardName, string>> = {
    today: 'Today',
    agent: 'Agent',
    needs: 'Waiting for your decision',
    start: 'Start',
    agents: 'Agents',
    plugins: 'Plugins',
    plugin: 'Plugin',
};

const sparkWidth = 64;
const sparkHeight = 24;

const spark = (tile: TodayTile): Html | null => sparkOf(tile.label, tile.series);

/** A count's days as a sparkline, named by the count; none for fewer than two days. */
function sparkOf(label: string, series: readonly number[] | null): Html | null {
    const points = series === null ? null : sparkline(series, sparkWidth, sparkHeight);
    return points === null
        ? null
        : html`<svg
              class="jcards-spark"
              width="${sparkWidth}"
              height="${sparkHeight}"
              viewBox="0 0 ${sparkWidth} ${sparkHeight}"
              role="img"
              aria-label="${label} by day"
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
    return waitingList(shown, rest, canSend, true);
}

/** "Waiting for your decision": the rows as Desktop's needs card lists them, each opened by asking for it. */
function waitingList(shown: readonly WaitingLine[], rest: number, canSend: boolean, more: boolean): Html | null {
    const rows = rowsView({ shown: [...shown], rest }, canSend, null, more);
    return rows === null
        ? null
        : html`<div class="card-lab">Waiting for your decision</div>
              ${rows}`;
}

/** The pane's Recent activity, as the Dashboard's card draws it; the agent's name is text here, never a link. */
function recent(facts: TodayFacts, now: number): Html {
    const rows = recentRows(facts, now);
    return html`<div class="card-lab">${t('dash.activity')}</div>
        ${
            rows.length === 0
                ? html`<div class="card-empty">${t('dash.activity.none')}</div>`
                : html`<div class="jcards-recent">
                      ${rows.map(
                          (row) =>
                              html`<div class="dash-line" data-id="${row.id}">
                                  <div><b>${row.words}</b> <span class="meta">${row.campaign}</span></div>
                                  <div class="meta">${row.age}</div>
                              </div>`,
                      )}
                  </div>`
        }`;
}

function today(facts: TodayFacts, view: View): Html {
    const lead = headline(facts);
    return html`${lead === null ? null : html`<p class="jcards-lead">${lead}</p>`}
        <div class="dash-tiles jcards-tiles${view.wide ? ' wide' : ''}" role="group" aria-label="${t('dash.tiles')}">
            ${todayTiles(facts, view.wide).map(tileView)}
        </div>
        ${waiting(facts, view.now, view.canSend)} ${view.wide ? recent(facts, view.now) : null}`;
}

/** What is left before Go, at the top: three facts, each with a tick or a dash. */
function readyView(facts: StartFacts): Html | null {
    const ready = readyFacts(facts);
    return ready.length === 0
        ? null
        : html`<div class="card-lab">Before Go</div>
              <ul class="jcards-ready">
                  ${ready.map(
                      (fact) =>
                          html`<li data-done="${fact.done ? 'true' : 'false'}">
                              <span class="jcards-tick" aria-hidden="true">${fact.done ? '✓' : '–'}</span>${fact.text}
                          </li>`,
                  )}
              </ul>`;
}

/** The model's words, in the dashed box of Desktop's plan card, under Desktop's labels; only where words were passed. */
function proposal(facts: StartFacts): Html | null {
    if (!showsProposal(facts)) return null;
    return html`<div class="card-lab">Jason’s proposal</div>
        <div class="card-ai">
            <dl class="proposal-rows">
                ${planRows(facts).map(
                    ([label, value]) =>
                        html`<div class="proposal-row">
                            <dt>${label}</dt>
                            <dd>${value}</dd>
                        </div>`,
                )}
            </dl>
        </div>`;
}

const problemsView = (problems: SendingLine['problems']): Html | null =>
    problems.length === 0
        ? null
        : html`<ul class="card-problems">
              ${problems.map(
                  (each) =>
                      html`<li>
                          ${each.code === null ? null : html`<code>${each.code}</code> `}${each.message ?? ''}
                      </li>`,
              )}
          </ul>`;

/**
 * The accounts: one grid for every channel, so the columns line up, as the accounts card draws its table; a channel's
 * own line under it; a real failure once, in the runtime's sentence with its code small; or the one calm line.
 */
function accountsBlock(facts: StartFacts): Html | null {
    const view = accountsView(facts);
    // With no agent the three facts already say that accounts are read for an agent: the line stands once.
    if (facts.campaign === null) return null;
    // Where sends go could not be read, Sending says so once and the accounts have nothing of their own to draw.
    if (view.line === null && view.rows.length + view.notes.length + view.failures.length === 0) return null;
    if (view.line !== null)
        return html`<div class="card-lab">Accounts</div>
            <div class="card-line meta">${view.line}</div>`;
    return html`<div class="card-lab">Accounts</div>
        ${view.failures.map(
            (failure) =>
                html`<div class="card-line jcards-failed">
                    ${failure.message}${failure.code === null ? null : html` <code>${failure.code}</code>`}
                </div>`,
        )}
        ${
            view.rows.length === 0
                ? null
                : html`<table class="card-tbl jcards-accounts">
                      <tbody>
                          ${view.rows.map(
                              (row) =>
                                  html`<tr>
                                      <td>
                                          ${row.name === null ? null : html`<div class="acct-name">${row.name}</div>`}
                                          ${
                                              row.address === null
                                                  ? null
                                                  : html`<div class="${row.name === null ? 'acct-name' : 'acct-sub'}">
                                                        ${row.address}
                                                    </div>`
                                          }
                                      </td>
                                      <td><span class="acct-chan">${row.channel}</span></td>
                                      <td>
                                          <span class="acct-chip ${row.ready ? 'ready' : ''}">${row.status}</span>${
                                              row.vendor === null
                                                  ? null
                                                  : html`<span class="meta"> · ${row.vendor}</span>`
                                          }
                                      </td>
                                  </tr>`,
                          )}
                      </tbody>
                  </table>`
        }
        ${view.notes.map((note) => html`<div class="card-line meta">${note}</div>`)}`;
}

/** How messages go, as the Agent report draws it, from the send modes; nothing where they were not read, never a guess. */
function modesBlock(facts: StartFacts): Html | null {
    const modes = modesOf(facts);
    return modes.length === 0
        ? null
        : html`<div class="card-lab">${t('modes.settings.heading')}</div>
              <ul class="card-modes">
                  ${modes.map((each) => html`<li>${each.kind}: <b>${each.mode}</b></li>`)}
              </ul>`;
}

/** Sending: the plugins named once, then each channel's own line in Desktop's words, then the account each goes through. */
function sendingBlock(facts: StartFacts): Html | null {
    const sending = sendingView(facts);
    const accounts = sendingAccounts(facts);
    if (sending.through.length === 0 && sending.lines.length === 0 && accounts.length === 0) return null;
    return html`<div class="card-lab">Sending</div>
        ${sending.through.map((line) => html`<div class="card-line">${line}</div>`)}
        ${sending.lines.map(
            (each) =>
                html`<div class="card-line">${each.text}</div>
                    ${problemsView(each.problems)}`,
        )}
        ${accounts.map((line) => html`<div class="card-line">${line}</div>`)}`;
}

function start(facts: StartFacts, view: View): Html {
    const go = goOf(facts);
    const record = html`<div class="card-lab">On record now</div>
        ${recordLines(facts).map((line) => html`<div class="card-status">${line}</div>`)}`;
    // Before Go: what is left, the proposal, the accounts, then what is on record with Sending. An agent past its draft
    // has no first steps: what is on record comes first, then its accounts, Sending and how messages go.
    const body = isStartable(facts)
        ? html`${readyView(facts)} ${proposal(facts)} ${accountsBlock(facts)}
              <div class="card-facts">${record} ${sendingBlock(facts)}</div>`
        : html`<div class="card-facts">${record}</div>
              ${accountsBlock(facts)} ${sendingBlock(facts)}`;
    return html`${body} ${modesBlock(facts)}
        ${
            go.sentence !== null && view.canSend
                ? html`<div class="ask-a">
                      <button
                          class="btn sm p"
                          type="button"
                          ${facts.campaign === null ? act('cards.go', 'create') : act('cards.go', 'start', facts.campaign.id)}
                      >
                          Go
                      </button>
                  </div>`
                : null
        }
        ${
            // What Go waits for stands where the button would, apart from How messages go.
            go.missing === null
                ? null
                : html`<div class="ask-a jcards-waits-for"><span class="meta">${go.missing}</span></div>`
        }
        <div class="card-line meta jcards-foot">${createsNothing}</div>`;
}

/** A count as the status card draws one: the number, a dash where it was not read, and its word; a sparkline beside it. */
const countView = (count: AgentCount): Html =>
    html`<div class="card-count" data-count="${count.key}">
        ${
            count.value === null
                ? html`<b class="dash-none" aria-label="${t('dash.tile.none')}">${t('dash.dash')}</b>`
                : html`<b>${count.value}</b>`
        }<span>${count.label}</span>${sparkOf(count.label, count.series)}
    </div>`;

/**
 * The Agent report: Desktop's status card with numbers. The pill and the sentence, Now, the last 30 days with the days
 * of Contacted and Replied, the rate and the bounce line, how messages go, and what waits with Review; in the pane, what
 * waits listed row by row.
 */
function agent(facts: AgentFacts, view: View): Html {
    const report = agentReport(facts, view.now);
    const lines = [report.rate, report.bounce].filter((line): line is string => line !== null);
    return html`${report.sentence === null ? null : html`<div class="card-status">${report.sentence}</div>`}
        <div class="card-lab">Now</div>
        ${
            report.now === null
                ? html`<div class="card-counts">
                      <div class="card-count">
                          <b class="dash-none" aria-label="${t('dash.tile.none')}">${t('dash.dash')}</b>
                      </div>
                  </div>`
                : html`<div class="card-counts">
                      ${report.now.map((count) =>
                          countView({ key: count.key, label: count.label, value: count.value, series: null }),
                      )}
                  </div>`
        }
        <div class="card-lab">Last 30 days</div>
        <div class="card-counts jcards-month">${report.month.map(countView)}</div>
        ${lines.length === 0 ? null : html`<div class="meta jcards-lines">${lines.join(' · ')}</div>`}
        ${
            report.modes.length === 0
                ? null
                : html`<div class="card-lab">${t('modes.settings.heading')}</div>
                      <ul class="card-modes">
                          ${report.modes.map((each) => html`<li>${each.kind}: <b>${each.mode}</b></li>`)}
                      </ul>`
        }
        ${
            report.needs === null
                ? null
                : html`<ul class="card-rows card-needs jcards-waits">
                      <li class="card-item">
                          <span class="card-name">${report.needs}</span>
                          ${
                              report.review && view.canSend && isId('campaign', facts.campaign.id)
                                  ? html`<button
                                        class="btn sm card-open"
                                        type="button"
                                        ${act('cards.review', facts.campaign.id)}
                                    >
                                        Review
                                    </button>`
                                  : null
                          }
                      </li>
                  </ul>`
        }
        ${
            // Review asks for this agent's items already; Today's More would ask for every agent's.
            view.wide ? waitingList(report.rows, report.rest, view.canSend, false) : null
        }`;
}

/** A number of a row: a dash where it was not read; Waiting on you stands out where it is more than none. */
function numberCell(value: number | null, key: string): Html {
    const strong = key === 'waiting' && value !== null && value > 0;
    return html`<td class="jcards-num jcards-${key}">
        ${
            value === null
                ? html`<b class="dash-none" aria-label="${t('dash.tile.none')}">${t('dash.dash')}</b>`
                : strong
                  ? html`<b>${value}</b>`
                  : value
        }
    </td>`;
}

/** One agent's row: its name and project, its status as the agent list says it, its numbers, and Open. */
function agentsRow(line: AgentsLine, view: View): Html {
    const opens = isId('campaign', line.id) && (view.serverTools === true || view.carried?.has(line.id) === true);
    const state = html`<span class="jcards-state"
        ><span class="jcards-dot ${line.tone}" aria-hidden="true"></span>${line.state}</span
    >`;
    return html`<tr data-id="${line.id}">
        <td class="jcards-agent">
            <div class="acct-name">${line.name}</div>
            <div class="acct-sub">
                ${line.project === null ? null : html`<span>${line.project}</span>`}<span class="jcards-narrow-state"
                    >${state}</span
                >
            </div>
        </td>
        <td class="jcards-col-state">${state}</td>
        ${numberCell(line.people, 'people')} ${numberCell(line.waiting, 'waiting')}
        ${numberCell(line.contacted, 'contacted')} ${numberCell(line.replied, 'replied')}
        <td class="jcards-open">
            ${
                // Open shows the agent's report inside the card, by its id: the one the result carried, or a fresh one
                // where the host runs the server's tools. No message is sent; where the move whispers, the words the
                // model is told go into the composer for Claude Code's plugin to take out again.
                opens
                    ? html`<button class="btn sm card-open" type="button" ${act('cards.report', line.id)}>Open</button>`
                    : null
            }
        </td>
    </tr>`;
}

/**
 * The Agents card: the agents in all and the people waiting on the person; a filter for All and for each status an agent
 * has, switched inside the card; the rows of the filter chosen; "4 of 19" where it counts more than it shows, with More
 * for a status; and the window Contacted and Replied count.
 */
function agentsCard(facts: AgentsFacts, view: View): Html {
    const filter = filterOf(facts, view.filter ?? null);
    const lines = agentsLines(facts, filter);
    const shown = agentsShown(facts, filter);
    const filters = agentsFilters(facts);
    const empty = facts.agents === 0 && !facts.agentsMore;
    return html`<div class="card-status jcards-agents-head">${agentsHead(facts)}</div>
        ${
            facts.agents === null || empty
                ? empty
                    ? html`<div class="card-empty">No agents yet.</div>`
                    : null
                : html`<div class="jcards-filters" role="group" aria-label="Agents by status">
                          ${filters.map(
                              (each) =>
                                  html`<button
                                      class="jcards-filter"
                                      type="button"
                                      aria-pressed="${each.key === filter ? 'true' : 'false'}"
                                      data-filter="${each.key}"
                                      ${act('cards.filter', each.key)}
                                  >
                                      ${each.label}<span class="jcards-filter-n">${each.count}</span>
                                  </button>`,
                          )}
                      </div>
                      <div class="jcards-agents-wrap">
                          <table class="card-tbl jcards-agents">
                              <thead>
                                  <tr>
                                      <th>Agent</th>
                                      <th class="jcards-col-state">Status</th>
                                      <th class="jcards-num jcards-people">People</th>
                                      <th class="jcards-num jcards-waiting" title="People waiting on you">Waiting</th>
                                      <th class="jcards-num jcards-contacted">Contacted</th>
                                      <th class="jcards-num jcards-replied">Replied</th>
                                      <th class="jcards-open"><span class="jcards-hidden">Open</span></th>
                                  </tr>
                              </thead>
                              <tbody>
                                  ${lines.map((line) => agentsRow(line, view))}
                              </tbody>
                          </table>
                      </div>
                      <div class="meta jcards-agents-foot">
                          <span>${agentsWindow(facts)}</span>
                          ${shown.line === null ? null : html`<span class="jcards-shown">${shown.line}</span>`}
                          ${
                              shown.more !== null && view.canSend
                                  ? html`<button class="card-more" type="button" ${act('cards.agents', shown.more)}>
                                        More
                                    </button>`
                                  : null
                          }
                      </div>`
        }`;
}

/** A refusal, as Desktop's cards say one: the runtime's code, then its words. */
export const refusalView = (said: Refusal): Html =>
    html`<div class="note am card-said" role="alert">
        ${said.code === null ? null : html`<code>${said.code}</code> `}${said.message}
    </div>`;

function body(answer: Answer, view: View): Html {
    if (answer.error !== null) return refusalView(answer.error);
    if (answer.card === 'today') return today(answer.today, view);
    if (answer.card === 'needs') return needsView(answer.needs, view);
    if (answer.card === 'agent') return agent(answer.agent, view);
    if (answer.card === 'agents') return agentsCard(answer.agents, view);
    if (answer.card === 'plugins') return pluginsView(answer.plugins);
    if (answer.card === 'plugin') return pluginView(answer.plugin, view.canSend);
    return start(answer.start, view);
}

/** The whole page: the card's frame, with Jason's mark, its header, "As of" and "Expand", and its body. */
export function pageView(view: View): Html {
    const { answer, failure } = view;
    const head =
        answer === null
            ? 'Jason'
            : answer.card === 'needs'
              ? needsHead(answer.needs)
              : answer.card === 'agent' && answer.error === null && answer.agent.campaign.name !== ''
                ? agentTitle(answer.agent)
                : answer.card === 'plugin' && answer.error === null && answer.plugin.plugin !== null
                  ? answer.plugin.plugin.name
                  : heads[answer.card];
    const at = answer?.asOf ? Date.parse(answer.asOf) : Number.NaN;
    // A report the list carried says that it is as of the list's read, on a line of its own under the title.
    const listRead = answer?.card === 'agent' && view.asOfList ? Date.parse(view.asOfList) : Number.NaN;
    // The agent's status pill stands on the title's line, beside the agent's name.
    const pill = answer?.card === 'agent' && answer.error === null ? agentReport(answer.agent, view.now).pill : null;
    const expand =
        // Only a card with facts to spread out moves into the pane; a refusal or a read under way stays where it is.
        view.canExpand && !view.wide && failure === null && answer !== null && answer.error === null
            ? html`<button class="btn sm ghost card-read" type="button" ${act('cards.expand')}>Expand</button>`
            : null;
    // Refresh asks for the same card again by a fixed sentence, with the card's own id where it has one.
    const again = answer === null || !view.canSend ? null : refreshArgs(answer);
    const refresh =
        again === null
            ? null
            : html`<button class="btn sm ghost card-read" type="button" ${act('cards.refresh', ...again)}>
                  Refresh
              </button>`;
    // New agent stands in the Agents card's header before Refresh: a new campaign set up with the person, asked for by
    // the agents strip's own sentence. Only on a card that was read.
    const create =
        answer?.card === 'agents' && answer.error === null && view.canSend
            ? html`<button class="btn sm card-read" type="button" ${act('cards.new')}>New agent</button>`
            : null;
    // The Start card takes the plan card's look for its proposal, its rows and its sending lines.
    const kind = answer?.card === 'start' ? ' chat-proposal' : '';
    // The way back from one agent's report to the list, inside the card's own frame: no message is sent; where the move
    // whispers, the words the model is told go into the composer for Claude Code's plugin to take out again.
    const back =
        answer?.card === 'agent' && view.canList === true
            ? html`<button class="jcards-back" type="button" ${act('cards.list')}>← All agents</button>`
            : null;
    return html`<div class="ask chat-card chat-data jcards-card${kind}" role="group" aria-label="${head}">
        ${back}
        <div class="ask-h card-top">
            <span class="jcards-mark" aria-hidden="true"></span>
            <span class="card-head">${head}</span>
            ${pill === null ? null : html`<span class="pillc card-state ${pill.tone}">${pill.state}</span>`}
            ${Number.isNaN(at) || !Number.isNaN(listRead) ? null : html`<span class="meta card-asof">${asOf(at, view.zone)}</span>`}
            ${
                // New agent, Refresh and Expand are one group: at the right end of the title's line where it fits, else whole on
                // a line of its own, right-aligned.
                create === null && refresh === null && expand === null
                    ? null
                    : html`<span class="jcards-acts">${create} ${refresh} ${expand}</span>`
            }
        </div>
        ${
            Number.isNaN(listRead)
                ? null
                : html`<div class="meta jcards-asof-list">${asOf(listRead, view.zone)}, when the list was read.</div>`
        }
        ${
            failure !== null
                ? refusalView(failure)
                : answer === null
                  ? html`<div class="card-reading" role="status">Reading...</div>`
                  : body(answer, view)
        }
        ${
            view.refused === true
                ? html`<div class="meta jcards-refused" role="status">
                      That did not go through: nothing was added to your message.
                  </div>`
                : null
        }
    </div>`;
}

/** What Refresh asks for: the card's name, and its agent's id where it is one agent's; null where that id is not of the runtime's shape. */
function refreshArgs(answer: Answer): [string] | [string, string] | null {
    const agentOf = (card: string, id: string | null | undefined): [string, string] | null =>
        isId('campaign', id) ? [card, id] : null;
    switch (answer.card) {
        case 'today':
            return ['today'];
        case 'agent':
            return answer.error === null ? agentOf('agent', answer.agent.campaign.id) : null;
        case 'needs':
            return answer.needs.campaign === null ? ['needs'] : agentOf('needs', answer.needs.campaign.id);
        case 'start':
            return answer.start.campaign === null ? ['start'] : agentOf('start', answer.start.campaign.id);
        case 'agents':
            return ['agents'];
        // The Plugins card by fixed words; the card of one entry has All plugins instead, since a sentence never carries
        // a plugin's id, which is the catalog's text.
        case 'plugins':
            return ['plugins'];
        case 'plugin':
            return null;
    }
}
