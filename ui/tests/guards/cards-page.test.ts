import { existsSync, readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { buildCards, cardsPage } from '../../scripts/cards-lib.mjs';

// Guard 9: the cards page the executable embeds is committed built, and it is exactly what `npm run cards` makes from
// the sources now. The build is the same bytes on Windows and on Linux, so a page built on either holds here.
describe('the committed cards page', () => {
    it('is what the build makes from the sources now', async () => {
        const built = await buildCards();
        const committed = existsSync(cardsPage) ? readFileSync(cardsPage, 'utf8') : null;
        // The message is the fix; the whole page in a diff says nothing more.
        expect(committed === built, 'The cards page is stale: run npm run cards in ui/ and commit it.').toBe(true);
    }, 60_000);

    it('asks for nothing outside itself', () => {
        const page = readFileSync(cardsPage, 'utf8');
        expect(page.match(/\b(?:src|href)\s*=\s*["']?(?!data:|#)[^\s"'>]+/gi) ?? []).toEqual([]);
        expect(page.match(/url\((?!["']?data:)[^)]*\)/gi) ?? []).toEqual([]);
        expect(page.match(/@import/gi) ?? []).toEqual([]);
    });
});
