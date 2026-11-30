import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// A framed document whose root declares no colour scheme is light to the browser. In a host whose own document is
// dark, Chromium then gives the frame an opaque light canvas, and it shows as a white rim around the card. So the
// page's root carries the colour scheme of the theme the page applies, chosen the three ways the console chooses it,
// while html and body keep no ground of their own: the ground is the conversation's.
const sheet = readFileSync(join(import.meta.dirname, 'cards.css'), 'utf8')
    .replace(/\/\*[\s\S]*?\*\//g, '')
    .replace(/\s+/g, ' ');

/** The declarations of every rule whose selector list is exactly the one given, at the top or inside the media query. */
function declarations(selector: string, media: string | null = null): string[] {
    const scope = media === null ? sheet.replace(/@media[^{]*\{(?:[^{}]*\{[^{}]*\})*[^{}]*\}/g, '') : mediaBody(media);
    const found: string[] = [];
    for (const match of scope.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
        if (match[1]!.trim() === selector) found.push(match[2]!.trim());
    }
    return found;
}

function mediaBody(media: string): string {
    const start = sheet.indexOf(`@media ${media} {`);
    if (start < 0) return '';
    let depth = 0;
    for (let at = sheet.indexOf('{', start); at < sheet.length; at++) {
        if (sheet[at] === '{') depth++;
        if (sheet[at] === '}' && --depth === 0) return sheet.slice(sheet.indexOf('{', start) + 1, at);
    }
    return '';
}

describe("the page's canvas", () => {
    it('takes the colour scheme of the theme the host names', () => {
        expect(declarations(":root[data-theme='dark']")).toContain('color-scheme: dark;');
        expect(declarations(':root')).toContain('color-scheme: light;');
    });

    it("takes the system's scheme where the host names no theme", () => {
        expect(declarations(":root:not([data-theme='light'])", '(prefers-color-scheme: dark)')).toContain(
            'color-scheme: dark;',
        );
    });

    it('keeps html and body without a ground of their own', () => {
        const ground = declarations('html, body').join(' ');
        expect(ground).toContain('background: transparent;');
    });
});
