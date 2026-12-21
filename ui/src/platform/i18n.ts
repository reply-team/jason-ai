import { en, type MessageKey } from '../locale/en';

/** The language the words are in: the one table's. */
export const language = 'en';

/** The document says which language it is in, for a screen reader and for the browser's spelling and hyphenation. */
export function startLocale(): void {
    if (typeof document !== 'undefined') document.documentElement.lang = language;
}

/** A word of the shell, from the one table; `{name}` takes its parameter. */
export function t(message: MessageKey, parameters: Readonly<Record<string, string>> = {}): string {
    return en[message].replace(/\{(\w+)\}/g, (whole, name: string) => parameters[name] ?? whole);
}

/** Parts joined into one phrase as the language joins them ("a, b and c"). */
export function joined(parts: readonly string[]): string {
    return new Intl.ListFormat(language, { type: 'conjunction' }).format(parts);
}
