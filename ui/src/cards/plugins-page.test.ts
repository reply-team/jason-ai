import { describe, expect, it } from 'vitest';
import { installOf } from '../../../embedded/claude-code/hooks/bridge-core';
import { markupOf } from '../console/html';
import { readAnswer } from './answer';
import { pageView, type View } from './page';
import { sentenceOf } from './press';

const row = (id: string, state: string, over: Record<string, unknown> = {}) => ({
    id,
    name: `Name of <b>${id}</b>`,
    description: `What ${id} does, <i>in one line</i>.`,
    state,
    kind: 'provider',
    tags: ['messaging', '<script>'],
    official: true,
    placed: false,
    ...over,
});

const plugins = (over: Record<string, unknown> = {}) =>
    readAnswer({
        card: 'plugins',
        summary: 'The plugin catalog lists 3 plugins.',
        as_of: '2026-12-18T09:00:00.000Z',
        catalog: 'https://catalog.example/catalog.json',
        catalog_error: null,
        plugins: 3,
        ready: 1,
        coming_soon: 1,
        not_installable: 1,
        skipped: 1,
        placed: 1,
        entries: [
            row('reply', 'ready', { placed: true }),
            row('whatsapp-cloud', 'coming_soon'),
            row('beta-thing', 'not_installable'),
        ],
        entries_more: false,
        elsewhere: [{ id: 'handmade', version: '0.0.1', status: 'valid' }],
        placed_unread: null,
        ...over,
    });

/** A Plugin card's answer as the cards' server gives it in the result's `structuredContent`. */
const pluginCard = (entry: Record<string, unknown> | null, over: Record<string, unknown> = {}) => ({
    card: 'plugin',
    summary: 'reply is ready.',
    as_of: '2026-12-18T09:00:00.000Z',
    catalog: 'https://catalog.example/catalog.json',
    id: 'reply',
    plugin: entry,
    placed: false,
    placed_version: null,
    placed_unread: null,
    ...over,
});

const plugin = (entry: Record<string, unknown> | null, over: Record<string, unknown> = {}) =>
    readAnswer(pluginCard(entry, over));

const ready = {
    id: 'reply',
    name: 'Reply <b>bold</b>',
    description: 'Sends email and LinkedIn through Reply.',
    state: 'ready',
    kind: 'provider',
    tags: ['email', 'linkedin'],
    official: true,
    author: 'reply-team',
    category: 'Outreach',
    version: '1.4.0',
    digest: 'sha256:abcd',
    license: 'MIT',
    stars: null,
    install_command: 'jason plugin install reply',
};

const view = (answer: ReturnType<typeof readAnswer>, over: Partial<View> = {}): string =>
    markupOf(
        pageView({
            answer,
            failure: null,
            wide: false,
            canExpand: true,
            canSend: true,
            now: Date.parse('2026-12-18T09:00:00Z'),
            zone: 'UTC',
            ...over,
        }),
    );

describe('the Plugins card', () => {
    it('is headed Plugins, with the catalog counted and what is placed here', () => {
        const page = view(plugins());
        expect(page).toContain('<span class="card-head">Plugins</span>');
        expect(page).toContain('3 in the catalog · 1 ready · 1 coming soon · 1 not installable · 1 placed here');
        expect(page).toContain('1 entry of the catalog could not be read and was left out.');
    });

    it('draws a row per entry in the order given, each state in words, every text escaped', () => {
        const page = view(plugins());
        const ids = [...page.matchAll(/<tr data-id="([^"]+)"/g)].map(([, each]) => each);
        expect(ids).toEqual(['reply', 'whatsapp-cloud', 'beta-thing']);
        expect(page).toContain('Name of &lt;b&gt;reply&lt;/b&gt;');
        expect(page).toContain('&lt;i&gt;in one line&lt;/i&gt;');
        expect(page).toContain('&lt;script&gt;');
        expect(page).not.toContain('<script>');
        expect(page).toContain('Ready');
        expect(page).toContain('Coming soon');
        expect(page).toContain('Coming soon: planned by the Reply team, not installable yet.');
        expect(page).toContain('Not installable');
        expect(page).toContain('Official');
        expect(page).toContain('Placed here');
    });

    it('carries no install command, version or stars on a row, and no Open: a row sends nothing', () => {
        const page = view(plugins());
        expect(page).not.toContain('jason plugin install');
        expect(page).not.toContain('cards.report');
        expect(page).not.toContain('cards.open');
    });

    it('names what is placed here that the catalog does not list', () => {
        expect(view(plugins())).toContain('Placed here, not in the catalog: handmade 0.0.1');
    });

    it('says why what is placed here was not read, and marks no row as placed', () => {
        const page = view(
            plugins({
                placed: null,
                elsewhere: null,
                entries: [row('reply', 'ready', { placed: null })],
                placed_unread: "Jason's runtime is not running, so which plugins are placed here was not read.",
            }),
        );
        expect(page).toContain('Jason&#39;s runtime is not running, so which plugins are placed here was not read.');
        expect(page).not.toContain('Placed here');
    });

    it('says plainly that the catalog could not be read, offline, and still lists what is placed here', () => {
        const page = view(
            plugins({
                catalog_error: {
                    code: 'plugin_catalog_unreachable',
                    message: 'The plugin catalog could not be reached: this machine may be offline.',
                },
                plugins: null,
                entries: [],
                elsewhere: [{ id: 'reply', version: '1.4.0' }],
            }),
        );
        expect(page).toContain('<code>plugin_catalog_unreachable</code>');
        expect(page).toContain('this machine may be offline');
        expect(page).toContain('Placed here: reply 1.4.0');
        expect(page).not.toContain('not in the catalog');
        expect(page).not.toContain('<table');
    });

    it('has Refresh, which asks for the card again by fixed words alone', () => {
        const page = view(plugins());
        expect(page).toContain('data-action="cards.refresh" data-args="[&quot;plugins&quot;]"');
        expect(sentenceOf('cards.refresh', ['plugins'])).toBe('Show the Plugins card again.');
        expect(view(plugins(), { canSend: false })).not.toContain('cards.refresh');
    });
});

describe('the card of one plugin', () => {
    it('is headed by the entry name, escaped, and says it is ready, Official, with the one command that installs it', () => {
        const page = view(plugin(ready));
        expect(page).toContain('<span class="card-head">Reply &lt;b&gt;bold&lt;/b&gt;</span>');
        expect(page).toContain('Ready');
        expect(page).toContain('Official');
        expect(page).toContain('<code>jason plugin install reply</code>');
        expect(page).toContain('1.4.0');
        expect(page).toContain('email, linkedin');
        expect(page).toContain('Not placed here');
    });

    it('gives the digest a line of its own, whole, and the version beside the author, so a narrower column wraps neither', () => {
        const page = view(plugin(ready));
        expect(page).toContain('<div class="card-line meta jcards-build">sha256:abcd</div>');
        expect(page).toContain('By reply-team · Outreach · Version 1.4.0 · Licence MIT');
    });

    it('draws a Coming soon entry as planned and not installable, with no command, version, digest or stars', () => {
        const page = view(
            plugin({
                ...ready,
                state: 'coming_soon',
                version: '9.9.9',
                digest: 'sha256:feed',
                stars: 500,
                install_command: 'jason plugin install reply',
            }),
        );
        expect(page).toContain('Coming soon');
        expect(page).toContain('Planned, not installable yet');
        expect(page).not.toContain('jason plugin install');
        expect(page).not.toContain('9.9.9');
        expect(page).not.toContain('sha256:feed');
        expect(page).not.toContain('500');
    });

    it('shows an outside author entry with its stars and no command', () => {
        const page = view(plugin({ ...ready, official: false, stars: 42, install_command: null }));
        expect(page).toContain('42');
        expect(page).not.toContain('Official');
        expect(page).not.toContain('jason plugin install');
    });

    it('says it is placed here, with the version placed, and offers no install', () => {
        const page = view(plugin(ready, { placed: true, placed_version: '1.4.0', update_command: null }));
        expect(page).toContain('Placed here, 1.4.0');
        expect(page).not.toContain('jason plugin install');
        expect(page).not.toContain('To install it');
        expect(page).not.toContain('jason plugin update');
    });

    it('names the update line, never the install, where the catalog lists a newer version than the one placed', () => {
        const page = view(
            plugin(ready, { placed: true, placed_version: '1.3.9', update_command: 'jason plugin update reply' }),
        );
        expect(page).toContain('Placed here, 1.3.9');
        // The update brings the package to what this release publishes, which may stand behind the catalog: the card
        // never promises the catalog's version.
        expect(page).toContain('To update it</span>');
        expect(page).not.toContain('To update it to');
        expect(page).toContain('<code>jason plugin update reply</code>');
        expect(page).not.toContain('jason plugin install');
    });

    it('keeps the install line where what is placed was not read', () => {
        const page = view(plugin(ready, { placed: null, placed_unread: 'The runtime is not running.' }));
        expect(page).toContain('<code>jason plugin install reply</code>');
    });

    it('draws a refusal, offline or an id the catalog does not list, as the other cards draw one', () => {
        const page = view(
            plugin(null, {
                error: { code: 'plugin_not_in_catalog', message: "The plugin catalog lists no plugin 'nope'." },
            }),
        );
        expect(page).toContain('<code>plugin_not_in_catalog</code>');
        expect(page).toContain('<span class="card-head">Plugin</span>');
    });

    it("offers Install on a ready plugin of Jason's own that is not placed here, by fixed words with no id", () => {
        const page = view(plugin(ready));
        expect(page).toContain('data-action="cards.install"');
        expect(page).toContain('>Install</button>');
        expect(sentenceOf('cards.install', [])).toBe('Install the plugin this card shows.');
        expect(sentenceOf('cards.install', ['reply'])).toBeNull();
    });

    it("offers no Install where the plugin is placed, not known to be unplaced, coming soon, an outside author's, or the host takes no message", () => {
        expect(view(plugin(ready, { placed: true, placed_version: '1.4.0' }))).not.toContain('cards.install');
        expect(view(plugin(ready, { placed: null, placed_unread: 'The runtime is not running.' }))).not.toContain(
            'cards.install',
        );
        expect(view(plugin({ ...ready, state: 'coming_soon', install_command: null }))).not.toContain('cards.install');
        expect(view(plugin({ ...ready, official: false, install_command: null }))).not.toContain('cards.install');
        expect(view(plugin(ready), { canSend: false })).not.toContain('cards.install');
    });

    it("draws Install exactly where the composer bridge allows Install's sentence after the card's call", () => {
        // The bridge reads the same answer and allows the sentence only where the page draws the button: a press on an
        // older card is sent only where the last card drew Install too.
        const cases: [Record<string, unknown> | null, Record<string, unknown>][] = [
            [ready, {}],
            [ready, { placed: true, placed_version: '1.4.0' }],
            [ready, { placed: null, placed_unread: 'The runtime is not running.' }],
            [{ ...ready, state: 'coming_soon' }, {}],
            [{ ...ready, state: 'not_installable' }, {}],
            [{ ...ready, official: false, stars: 42 }, {}],
            [{ ...ready, install_command: null }, {}],
            [{ ...ready, install_command: '' }, {}],
            [{ ...ready, official: 'true' }, {}],
            [null, { error: { code: 'plugin_not_in_catalog', message: 'No such plugin.' } }],
        ];
        for (const [entry, over] of cases) {
            const card = pluginCard(entry, over);
            const drawn = view(readAnswer(card)).includes('data-action="cards.install"');
            expect(installOf({ structuredContent: card }), JSON.stringify(card)).toBe(drawn);
        }
        expect(installOf({ structuredContent: pluginCard(ready) })).toBe(true);
    });

    it('has All plugins, which asks for the Plugins card by fixed words, and no Refresh carrying the id', () => {
        const page = view(plugin(ready));
        expect(page).toContain('data-action="cards.plugins"');
        expect(page).not.toContain('data-action="cards.refresh"');
        expect(sentenceOf('cards.plugins', [])).toBe('Show the Plugins card.');
        expect(sentenceOf('cards.plugins', ['reply'])).toBeNull();
        expect(view(plugin(ready), { canSend: false })).not.toContain('cards.plugins');
    });
});
