// The cards page: one self-contained HTML file the MCP server of `jason mcp-server` serves as `ui://jason/cards.html`.
// The host frames it with no network, so its script, its styles, Jason's mark and the Latin part of Inter are all inside
// it. Vite compiles the page's TypeScript and the console's stylesheets; this file puts them into the one document by
// hand, which is all a plugin for it would do. The committed copy is held to what this builds by a guard.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { build } from 'vite';

const ui = join(import.meta.dirname, '..');

/** Where the built page is committed: beside the server that serves it, embedded in the executable. */
export const cardsPage = join(ui, '..', 'dotnet', 'src', 'Jason.Cli', 'Cards', 'cards.html');

/** Inter's Latin face, as the font package writes it, with its file inlined: other scripts fall to the system font. */
function latinInter() {
    const dir = join(ui, 'node_modules', '@fontsource-variable', 'inter');
    const sheet = readFileSync(join(dir, 'wght.css'), 'utf8');
    const face = /\/\* inter-latin-wght-normal \*\/\s*(@font-face\s*\{[^}]*\})/.exec(sheet)?.[1];
    if (face === undefined) throw new Error('The font package no longer has the Latin face of Inter where it was.');
    return face.replace(/url\(\.\/files\/([\w.-]+\.woff2)\)/, (_, file) => {
        const data = readFileSync(join(dir, 'files', file)).toString('base64');
        return `url(data:font/woff2;base64,${data})`;
    });
}

/** Text that may stand inside an element of raw text: its end tag can never appear in it. */
function raw(text, tag) {
    return text.replace(new RegExp(`</(${tag})`, 'gi'), '<\\/$1');
}

/** The page, built: the same bytes for the same sources on any machine. */
export async function buildCards() {
    const result = await build({
        configFile: false,
        root: ui,
        mode: 'production',
        logLevel: 'silent',
        publicDir: false,
        build: {
            write: false,
            minify: true,
            sourcemap: false,
            cssCodeSplit: false,
            modulePreload: false,
            // Every asset a stylesheet names (the mark) goes inside the page as a data URI: the frame fetches nothing.
            assetsInlineLimit: () => true,
            lib: {
                entry: join(ui, 'src', 'cards', 'main.ts'),
                formats: ['iife'],
                name: 'jasonCards',
                fileName: () => 'cards.js',
                cssFileName: 'cards',
            },
        },
    });
    const outputs = (Array.isArray(result) ? result : [result]).flatMap((each) => each.output);
    const script = outputs.filter((each) => each.type === 'chunk');
    const styles = outputs.filter((each) => each.type === 'asset' && each.fileName.endsWith('.css'));
    if (script.length !== 1 || styles.length !== 1)
        throw new Error(
            `The cards build made ${script.length} scripts and ${styles.length} stylesheets, not one of each.`,
        );
    const css = `${latinInter()}\n${String(styles[0].source).trim()}`;
    const js = script[0].code.trim();
    return [
        '<!doctype html>',
        '<!-- Built from ui/src/cards by `npm run cards` in ui/; never edited by hand. -->',
        '<html lang="en">',
        '<head>',
        '<meta charset="utf-8">',
        '<meta name="viewport" content="width=device-width, initial-scale=1">',
        '<title>Jason</title>',
        `<style>${raw(css, 'style')}</style>`,
        '</head>',
        '<body>',
        '<div id="card" class="jc-console jcards"></div>',
        `<script>${raw(js, 'script')}</script>`,
        '</body>',
        '</html>',
        '',
    ].join('\n');
}
