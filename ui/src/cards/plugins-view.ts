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

/** A state as a chip; on the card of one entry, the line under Coming soon beside it, on the same line. */
function stateView(state: PluginState, said: boolean): Html {
    const words = stateWords[state];
    return html`<span class="acct-chip ${words.tone}">${words.label}</span>${
            words.sub === null || !said ? null : html` <span class="meta">${words.sub}</span>`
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

/**
 * One row, on one short line so that the title and the five ready entries end above the fade Claude Code's desktop app
 * lays over the bottom of a folded card: the name with Official and Placed here, the state, the kind, which never breaks inside a word, and the
 * tags. The description is the row's title, and the entry's own card says it.
 */
function pluginRow(row: PluginRow): Html {
    return html`<tr data-id="${row.id}" title="${row.description ?? ''}">
        <td class="jcards-plugin">
            <span class="acct-name">${row.name}</span>${officialView(row.official)}${
                row.placed === true ? html` <span class="pillc jcards-placed">Placed here</span>` : null
            }
        </td>
        <td class="jcards-word">${stateView(row.state, false)}</td>
        <td class="jcards-word"><span class="acct-chan">${row.kind ?? ''}</span></td>
        <td class="meta jcards-tags">${row.tags.join(', ')}</td>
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
        ${
            facts.rows.some((row) => row.state === 'coming_soon')
                ? html`<div class="card-line meta">Coming soon: planned by the Reply team, not installable yet.</div>`
                : null
        }
        ${
            facts.rows.length === 0
                ? null
                : html`<div class="card-line meta">
                      Ask for one plugin to see its own card: what it does, and how it is installed.
                  </div>`
        }
        ${skipped === null ? null : html`<div class="card-line meta">${skipped}</div>`}
        ${shown === null ? null : html`<div class="card-line meta">${shown}</div>`}
        ${elsewhereView(facts.elsewhere, facts.catalogError === null)}
        ${facts.placedUnread === null ? null : html`<div class="card-line meta">${facts.placedUnread}</div>`}
        <div class="card-line meta jcards-foot">The card installs nothing.</div>`;
}

/** Facts of an entry on one line, each with its label where it needs one, joined by a dot; null where none has a value. */
function factsLine(parts: readonly (string | null)[]): string | null {
    const kept = parts.filter((part): part is string => part !== null && part !== '');
    return kept.length === 0 ? null : kept.join(' · ');
}

/** Whether the entry is placed here, in words: with the version placed, or why it was not read. */
function placedLine(facts: PluginFacts): string | null {
    if (facts.placed === true)
        return facts.placedVersion === null ? 'Placed here' : `Placed here, ${facts.placedVersion}`;
    if (facts.placed === false) return 'Not placed here';
    return facts.placedUnread;
}

/**
 * The one command the card names, as text, under its label on one line: none for a plugin placed here unless the catalog
 * lists a newer version than the one placed, which names the line that updates it, and never that version, since the
 * update brings what this release publishes, which may stand behind the catalog; the line that installs it for a ready
 * plugin of Jason's own that is not placed here, or where what is placed was not read.
 */
function commandView(facts: PluginFacts, ready: boolean): Html | null {
    const plugin = facts.plugin;
    if (plugin === null || !ready) return null;
    if (facts.placed === true)
        return facts.updateCommand === null
            ? null
            : html`<div class="card-line jcards-command">
                  <span class="card-lab">To update it</span> <code>${facts.updateCommand}</code>
              </div>`;
    return plugin.installCommand === null
        ? null
        : html`<div class="card-line jcards-command">
              <span class="card-lab">To install it</span> <code>${plugin.installCommand}</code>
          </div>`;
}

/**
 * Whether the card's answer offers Install: a ready plugin of Jason's own, with the line that installs it, known not to be
 * placed here. The card draws no button for it; the plugin strip under the card draws Install by the same rule
 * (`installOf` in `embedded/claude-code/hooks/plugin-core.ts`, held equal to this one by a test).
 */
export function offersInstall(facts: PluginFacts): boolean {
    const plugin = facts.plugin;
    return (
        plugin !== null &&
        plugin.state === 'ready' &&
        plugin.official &&
        plugin.installCommand !== null &&
        facts.placed === false
    );
}

/**
 * The card of one entry, compact so that a usual entry stands whole under the height at which Claude Code's desktop app
 * folds a card (280 pixels): its description; its state, Official where it is Jason's own, its kind and tags on one line;
 * its author, category, and for a ready entry its version, licence and an outside author's stars on the next; for a ready
 * entry its digest, whole, on a line of its own; whether it is placed here; for a ready plugin of Jason's own the one command that installs it, as text,
 * or, where it is placed here, the one that updates it where the catalog lists a newer version. A Coming soon entry shows
 * no command, version, digest or stars. The card draws no Install: a press inside a card reaches Claude Code's desktop
 * app as an app's message, so Install is the plugin strip's, under the card, where `offersInstall` holds. All plugins
 * asks for the Plugins card.
 */
export function pluginView(facts: PluginFacts, canSend: boolean): Html {
    const plugin = facts.plugin;
    if (plugin === null)
        return canSend
            ? html`<div class="ask-a">
                  <button class="btn sm" type="button" ${act('cards.plugins')}>All plugins</button>
              </div>`
            : html``;
    const ready = plugin.state === 'ready';
    const placed = placedLine(facts);
    const all = canSend
        ? html`<button class="btn sm" type="button" ${act('cards.plugins')}>All plugins</button>`
        : null;
    const kindAndTags = factsLine([plugin.kind, plugin.tags.join(', ')]);
    const who = factsLine([
        plugin.author === null ? null : `By ${plugin.author}`,
        plugin.category,
        ready && plugin.version !== null ? `Version ${plugin.version}` : null,
        ready && plugin.license !== null ? `Licence ${plugin.license}` : null,
        ready && !plugin.official && plugin.stars !== null ? `Stars ${plugin.stars}` : null,
    ]);
    // The digest has its line to itself, whole: beside the version it wrapped on a narrower chat column.
    const build = ready ? plugin.digest : null;
    return html`${plugin.description === null ? null : html`<p class="jcards-lead">${plugin.description}</p>`}
        <div class="card-line jcards-facts">
            ${stateView(plugin.state, true)}${officialView(plugin.official)}${
                kindAndTags === null ? null : html` <span class="meta">${kindAndTags}</span>`
            }
        </div>
        ${who === null ? null : html`<div class="card-line meta">${who}</div>`}
        ${build === null ? null : html`<div class="card-line meta jcards-build">${build}</div>`}
        ${placed === null ? null : html`<div class="card-line meta">${placed}</div>`} ${commandView(facts, ready)}
        <div class="ask-a jcards-plugin-acts">
            ${all} <span class="meta jcards-foot">The card installs nothing.</span>
        </div>`;
}
