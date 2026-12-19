// The catalog's two cards: the Plugins card, every entry of the plugin store's catalog and what is placed here, and the
// card of one entry, which an agent shows when it offers a plugin. Pure markup from the answer alone, made with the
// console's `html` tag, which escapes every value it interpolates: every word of the catalog is the store's text, and
// the server has already shown each control character, direction override or line separator as U+FFFD. Nothing here
// installs: the one command a ready plugin of Jason's own is installed by, or for one placed here the one it is updated
// by where the catalog lists a newer version, is shown as text, and the only buttons put fixed words into the composer.
import { act } from '../console/actions';
import { html, type Html } from '../console/html';
import type { PluginFacts, PluginRow, PluginsFacts, PluginState } from './answer';

/** A state in the card's words, and the line under Coming soon: the entry is planned, and cannot be installed yet. */
const stateWords: Readonly<Record<PluginState, { label: string; tone: string; sub: string | null }>> = {
    ready: { label: 'Ready', tone: 'ready', sub: null },
    coming_soon: { label: 'Coming soon', tone: '', sub: 'Planned, not installable yet' },
    not_installable: { label: 'Not installable', tone: '', sub: null },
};

function stateView(state: PluginState): Html {
    const words = stateWords[state];
    return html`<span class="acct-chip ${words.tone}">${words.label}</span>${
            words.sub === null ? null : html`<div class="acct-sub">${words.sub}</div>`
        }`;
}

const officialView = (official: boolean): Html | null =>
    official ? html` <span class="pillc blue jcards-official">Official</span>` : null;

/** The head of the Plugins card: the catalog counted by state, and how many of its entries are placed here. */
export function pluginsHead(facts: PluginsFacts): string | null {
    if (facts.plugins === null) return null;
    const parts = [`${facts.plugins} in the catalog`];
    if (facts.ready !== null) parts.push(`${facts.ready} ready`);
    if (facts.comingSoon !== null) parts.push(`${facts.comingSoon} coming soon`);
    if (facts.notInstallable !== null && facts.notInstallable > 0)
        parts.push(`${facts.notInstallable} not installable`);
    if (facts.placed !== null) parts.push(`${facts.placed} placed here`);
    return parts.join(' · ');
}

function pluginRow(row: PluginRow): Html {
    return html`<tr data-id="${row.id}">
        <td class="jcards-plugin">
            <div class="acct-name">${row.name}${officialView(row.official)}</div>
            ${row.description === null ? null : html`<div class="acct-sub">${row.description}</div>`}
            ${row.placed === true ? html`<div class="acct-sub"><b>Placed here</b></div>` : null}
        </td>
        <td>${stateView(row.state)}</td>
        <td><span class="acct-chan">${row.kind ?? ''}</span></td>
        <td class="meta">${row.tags.join(', ')}</td>
    </tr>`;
}

/**
 * What is placed here that the catalog does not list: its ids and versions, on one line. Where the catalog was not
 * read, nothing is known of what it lists, so the line says only that these are placed here.
 */
function elsewhereView(elsewhere: PluginsFacts['elsewhere'], catalogRead: boolean): Html | null {
    if (elsewhere === null || elsewhere.length === 0) return null;
    const named = elsewhere.map((each) => (each.version === null ? each.id : `${each.id} ${each.version}`)).join(', ');
    return catalogRead
        ? html`<div class="card-line meta">Placed here, not in the catalog: ${named}</div>`
        : html`<div class="card-line meta">Placed here: ${named}</div>`;
}

/** A refusal as the other cards draw one: its code, then its words. */
const said = (refusal: { code: string | null; message: string }): Html =>
    html`<div class="note am card-said" role="alert">
        ${refusal.code === null ? null : html`<code>${refusal.code}</code> `}${refusal.message}
    </div>`;

/**
 * The Plugins card: the catalog counted, a row for each entry with its state, kind and tags, Official where it is
 * Jason's own and Placed here where it is; what is placed here that the catalog does not list; and, offline, the CLI's
 * own sentence in place of the rows.
 */
export function pluginsView(facts: PluginsFacts): Html {
    const head = pluginsHead(facts);
    const skipped =
        facts.skipped !== null && facts.skipped > 0
            ? facts.skipped === 1
                ? '1 entry of the catalog could not be read and was left out.'
                : `${facts.skipped} entries of the catalog could not be read and were left out.`
            : null;
    const shown =
        facts.rowsMore && facts.plugins !== null ? `${facts.rows.length} of ${facts.plugins} are listed.` : null;
    return html`${head === null ? null : html`<div class="card-status">${head}</div>`}
        ${facts.catalogError === null ? null : said(facts.catalogError)}
        ${
            facts.rows.length === 0
                ? facts.catalogError === null
                    ? html`<div class="card-empty">The catalog lists no plugins.</div>`
                    : null
                : html`<div class="jcards-agents-wrap">
                      <table class="card-tbl jcards-plugins">
                          <thead>
                              <tr>
                                  <th>Plugin</th>
                                  <th>State</th>
                                  <th>Kind</th>
                                  <th>Tags</th>
                              </tr>
                          </thead>
                          <tbody>
                              ${facts.rows.map(pluginRow)}
                          </tbody>
                      </table>
                  </div>`
        }
        ${skipped === null ? null : html`<div class="card-line meta">${skipped}</div>`}
        ${shown === null ? null : html`<div class="card-line meta">${shown}</div>`}
        ${elsewhereView(facts.elsewhere, facts.catalogError === null)}
        ${facts.placedUnread === null ? null : html`<div class="card-line meta">${facts.placedUnread}</div>`}
        <div class="card-line meta jcards-foot">The card installs nothing.</div>`;
}

/** One fact of an entry, under its label; nothing where it has no value. */
const fact = (label: string, value: string | number | null): Html | null =>
    value === null || value === ''
        ? null
        : html`<div class="proposal-row">
              <dt>${label}</dt>
              <dd>${value}</dd>
          </div>`;

/** Whether the entry is placed here, in words: with the version placed, or why it was not read. */
function placedLine(facts: PluginFacts): string | null {
    if (facts.placed === true)
        return facts.placedVersion === null ? 'Placed here' : `Placed here, ${facts.placedVersion}`;
    if (facts.placed === false) return 'Not placed here';
    return facts.placedUnread;
}

/**
 * The one command the card names, as text: none for a plugin placed here unless the catalog lists a newer version than
 * the one placed, which names the line that updates it; the line that installs it for a ready plugin of Jason's own that
 * is not placed here, or where what is placed was not read.
 */
function commandView(facts: PluginFacts, ready: boolean): Html | null {
    const plugin = facts.plugin;
    if (plugin === null || !ready) return null;
    if (facts.placed === true)
        return facts.updateCommand === null
            ? null
            : html`<div class="card-lab">
                      ${plugin.version === null ? 'To update it' : `To update it to ${plugin.version}`}
                  </div>
                  <div class="card-line"><code>${facts.updateCommand}</code></div>`;
    return plugin.installCommand === null
        ? null
        : html`<div class="card-lab">To install it</div>
              <div class="card-line"><code>${plugin.installCommand}</code></div>`;
}

/**
 * The card of one entry: its description, its state, Official where it is Jason's own, its kind, tags and what else the
 * catalog says, whether it is placed here, and for a ready plugin of Jason's own the one command that installs it, as
 * text, or, where it is placed here, the one that updates it where the catalog lists a newer version. A Coming soon
 * entry shows no command, version, digest or stars; All plugins asks for the Plugins card.
 */
export function pluginView(facts: PluginFacts, canSend: boolean): Html {
    const plugin = facts.plugin;
    const all = canSend
        ? html`<div class="ask-a">
              <button class="btn sm" type="button" ${act('cards.plugins')}>All plugins</button>
          </div>`
        : null;
    if (plugin === null) return html`${all}`;
    const ready = plugin.state === 'ready';
    const placed = placedLine(facts);
    return html`${plugin.description === null ? null : html`<p class="jcards-lead">${plugin.description}</p>`}
        <div class="card-line">${stateView(plugin.state)}${officialView(plugin.official)}</div>
        <dl class="proposal-rows">
            ${fact('Kind', plugin.kind)} ${fact('Tags', plugin.tags.join(', '))} ${fact('Author', plugin.author)}
            ${fact('Category', plugin.category)} ${ready ? fact('Version', plugin.version) : null}
            ${ready ? fact('Digest', plugin.digest) : null} ${ready ? fact('Licence', plugin.license) : null}
            ${ready && !plugin.official ? fact('Stars', plugin.stars) : null}
        </dl>
        ${placed === null ? null : html`<div class="card-line meta">${placed}</div>`} ${commandView(facts, ready)}
        ${all}
        <div class="card-line meta jcards-foot">The card installs nothing.</div>`;
}
