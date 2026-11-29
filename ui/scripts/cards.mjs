// `npm run cards` builds the cards page and writes it where the server embeds it; `npm run cards -- --check` writes
// nothing and fails when the committed page is not what the build makes now.
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, relative } from 'node:path';
import { buildCards, cardsPage } from './cards-lib.mjs';

const built = await buildCards();
const where = relative(process.cwd(), cardsPage);
if (process.argv.includes('--check')) {
    const committed = existsSync(cardsPage) ? readFileSync(cardsPage, 'utf8') : null;
    if (committed !== built) {
        console.error(`${where} is not what the build makes: run npm run cards in ui/ and commit it.`);
        process.exit(1);
    }
    console.log(`${where} is what the build makes.`);
} else {
    mkdirSync(dirname(cardsPage), { recursive: true });
    writeFileSync(cardsPage, built);
    console.log(`${where}: ${Buffer.byteLength(built)} bytes.`);
}
