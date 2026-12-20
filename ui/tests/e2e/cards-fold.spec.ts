import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';

// What only a browser can measure of the catalog's cards: where they stand against the height at which Claude Code's
// desktop app folds a card under "Show more", 280 pixels of the card's frame, and the fade the host lays over the
// bottom of a folded card, about 80 pixels (read from a picture of the app, give or take 20; no code of the host says
// it). The card of one usual entry stands whole under the fold, with no Install of its own (Install is the plugin strip's,
// under the card); the Plugins card has its title line and its ready rows above the fade, as many as fit there, and the
// number is reported; and no row's kind breaks inside a word. The page is the cards page the executable embeds, framed by
// a stand-in host at the width of the chat column on a 15-inch laptop and at a narrower one, and handed an answer the
// cards' server would give for the catalog as it is (the C# tests' fixture of the store's file). No runtime is started.
const FOLD = 280;
/** The fade over a folded card's bottom, 80 pixels as read from a picture of the app (give or take 20): a row that ends below the line it starts on is dimmed or hidden. */
const FADE = 80;
/** Where the fade starts: what ends at or above it is read clear. */
const CLEAR = FOLD - FADE;
/** The ready rows the Plugins card holds clear of the fade, at both widths. */
const READY_CLEAR = 5;
/** The chat column on a 15-inch laptop, and a narrower one. */
const COLUMNS = [720, 600] as const;

const root = fileURLToPath(new URL('../../../', import.meta.url));
const cardsPage = readFileSync(`${root}dotnet/src/Jason.Cli/Cards/cards.html`, 'utf8');

interface Entry {
    id: string;
    name: string;
    description: string;
    availability: string;
    kind: string;
    tags: string[];
    sourceType?: string;
    author?: string;
    category?: string;
    version?: string;
    digest?: string;
    license?: string;
}

const catalog = JSON.parse(
    readFileSync(`${root}dotnet/tests/Jason.Cli.Tests/Plugins/Catalog/catalog.json`, 'utf8'),
) as { plugins: Entry[] };
const stateOf = (entry: Entry) =>
    entry.availability === 'installable'
        ? 'ready'
        : entry.availability === 'coming-soon'
          ? 'coming_soon'
          : 'not_installable';
const entry = (id: string): Entry => catalog.plugins.find((each) => each.id === id)!;

/** The card of one entry, as show_plugin answers it. */
function one(id: string, placed: boolean, placedVersion: string | null = null, update: string | null = null) {
    const found = entry(id);
    const ready = stateOf(found) === 'ready';
    return {
        card: 'plugin',
        summary: 'The card installs nothing.',
        as_of: '2026-12-19T05:40:00.000Z',
        catalog: 'https://catalog.example/catalog.json',
        id,
        plugin: {
            id,
            name: found.name,
            description: found.description,
            state: stateOf(found),
            kind: found.kind,
            tags: found.tags,
            official: found.sourceType === 'official',
            author: found.author ?? null,
            category: found.category ?? null,
            version: ready ? (found.version ?? null) : null,
            digest: ready ? (found.digest ?? null) : null,
            license: ready ? (found.license ?? null) : null,
            stars: null,
            install_command: ready ? `jason plugin install ${id}` : null,
        },
        placed,
        placed_version: placedVersion,
        placed_status: placed ? 'valid' : null,
        placed_unread: null,
        update_command: update,
    };
}

/** The Plugins card, as show_plugins answers it: ready entries first, then Coming soon, each in the catalog's order. */
function list() {
    const rank = (each: Entry) => ({ ready: 0, coming_soon: 1 })[stateOf(each) as 'ready' | 'coming_soon'] ?? 2;
    const ordered = [...catalog.plugins].sort((a, b) => rank(a) - rank(b));
    return {
        card: 'plugins',
        summary: 'The card installs nothing.',
        as_of: '2026-12-19T05:40:00.000Z',
        catalog: 'https://catalog.example/catalog.json',
        catalog_error: null,
        generated_at: null,
        placed_unread: null,
        plugins: catalog.plugins.length,
        ready: catalog.plugins.filter((each) => stateOf(each) === 'ready').length,
        coming_soon: catalog.plugins.filter((each) => stateOf(each) === 'coming_soon').length,
        not_installable: 0,
        skipped: 0,
        placed: 1,
        entries: ordered.map((each) => ({
            id: each.id,
            name: each.name,
            description: each.description.slice(0, 160),
            state: stateOf(each),
            kind: each.kind,
            tags: each.tags,
            official: each.sourceType === 'official',
            placed: each.id === 'telegram',
        })),
        entries_more: false,
        elsewhere: [],
    };
}

/** A host that frames the page, answers its handshake, hands it the answer and keeps the heights it says. */
const hostPage = (answer: unknown, column: number) => `<!doctype html><html><body style="margin:0">
<iframe id="card" src="https://card.test/cards.html" style="width:${column}px;height:2000px;border:0"></iframe>
<script>
window.sizes = [];
const frame = document.getElementById('card');
window.addEventListener('message', (event) => {
    const message = event.data;
    if (!message || message.jsonrpc !== '2.0') return;
    const post = (reply) => frame.contentWindow.postMessage(reply, '*');
    if (message.method === 'ui/initialize')
        post({ jsonrpc: '2.0', id: message.id, result: { protocolVersion: '2026-01-26',
            hostCapabilities: { message: {}, serverTools: {} },
            hostContext: { theme: 'dark', displayMode: 'inline', availableDisplayModes: ['inline', 'fullscreen'] } } });
    else if (message.method === 'ui/notifications/initialized')
        post({ jsonrpc: '2.0', method: 'ui/notifications/tool-result',
            params: { content: [{ type: 'text', text: 'card' }], structuredContent: ${JSON.stringify(answer)} } });
    else if (message.method === 'ui/notifications/size-changed') window.sizes.push(message.params.height);
});
</script></body></html>`;

/** The page framed with this answer, once it has said its size and stopped changing it. */
async function drawn(page: Page, answer: unknown, column: number) {
    const host = hostPage(answer, column);
    await page.route('https://card.test/**', (route) => route.fulfill({ contentType: 'text/html', body: cardsPage }));
    await page.route('https://host.test/**', (route) => route.fulfill({ contentType: 'text/html', body: host }));
    await page.setViewportSize({ width: column + 40, height: 1200 });
    await page.goto('https://host.test/');
    const sizes = () => page.evaluate(() => (window as unknown as { sizes: number[] }).sizes);
    await expect.poll(async () => (await sizes()).length).toBeGreaterThan(0);
    // Settled: the same height said twice, half a second apart.
    let last = -1;
    await expect
        .poll(
            async () => {
                const now = (await sizes()).at(-1)!;
                const settled = now === last;
                last = now;
                return settled;
            },
            { intervals: [500] },
        )
        .toBe(true);
    return { height: last, frame: page.frameLocator('#card') };
}

/** The words a card says where the runtime is not running, so what is placed here was not read (`PlacedNotRunning`). */
const NOT_RUNNING =
    "Jason's runtime is not running, so which plugins are placed here was not read; `jason runtime start` starts it.";

/** The card of one entry drawn while the runtime was not read: placed unknown, and the install line kept. */
function unread(id: string) {
    return { ...one(id, false), placed: null, placed_unread: NOT_RUNNING };
}

/**
 * Each case, and the widths at which it must stand whole under the fold. A usual entry does at both, the runtime read
 * or not; the longest description of the five ready does at 720 and is measured, not held, at 600, where docs/cards.md
 * says a long description may fold.
 */
const cases: readonly (readonly [string, unknown, readonly number[]])[] = [
    ['telegram not placed', one('telegram', false), [720, 600]],
    ['telegram placed', one('telegram', true, '1.0.0'), [720, 600]],
    [
        'telegram placed, with the update line',
        one('telegram', true, '0.9.0', 'jason plugin update telegram'),
        [720, 600],
    ],
    ['a Coming soon entry', one('apollo', false), [720, 600]],
    ['the journal forwarder, the longest description of the five ready', one('journal-forwarder', false), [720]],
    ['telegram with the runtime not running', unread('telegram'), [720, 600]],
];

test.describe('the catalog cards against the 280 pixels at which the host folds a card', () => {
    for (const column of COLUMNS) {
        for (const [name, answer, held] of cases) {
            test(`the card of one entry at ${column} px: ${name}`, async ({ page }) => {
                const { height, frame } = await drawn(page, answer, column);
                await expect(frame.locator('[data-action="cards.install"]')).toHaveCount(0);
                console.log(`${column} px, ${name}: ${height} px`);
                if (held.includes(column)) expect(height, name).toBeLessThanOrEqual(FOLD);
            });
        }

        test(`the Plugins card at ${column} px has its title line and its ready rows above the fade, and no kind breaks inside a word`, async ({
            page,
        }) => {
            const { frame } = await drawn(page, list(), column);
            const ready = frame.locator('tr[data-id]').filter({ hasText: 'Ready' });
            await expect(ready).toHaveCount(5);
            const bottoms = await ready.evaluateAll((rows) => rows.map((row) => row.getBoundingClientRect().bottom));
            const clear = bottoms.filter((bottom) => bottom <= CLEAR).length;
            console.log(
                `${column} px, the ready rows end at ${bottoms.join(', ')} px: ${clear} of ${bottoms.length} above the fade at ${CLEAR} px`,
            );
            expect(clear).toBe(READY_CLEAR);
            // Each kind stands on one line: a word broken inside it would draw on two.
            const lines = await frame
                .locator('.jcards-plugins .acct-chan')
                .evaluateAll((kinds) => kinds.map((kind) => kind.getClientRects().length));
            expect(lines.length).toBe(catalog.plugins.length);
            expect(lines.every((count) => count === 1)).toBe(true);
        });
    }
});
