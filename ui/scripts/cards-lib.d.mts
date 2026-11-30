/** Where the built cards page is committed, beside the server that serves it. */
export const cardsPage: string;
/** The cards page, built: one self-contained HTML document. */
export function buildCards(): Promise<string>;
