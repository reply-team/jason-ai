// The cards' closed sentences, one table: every sentence a button of a card's page puts into the message box, by its
// form, and beside them the one a strip alone sends, which no page puts there. Closed words, and ids of the runtime's shape (a prefix and a ULID of 26 uppercase Crockford characters), the
// same shape the page itself holds an id to. The composer bridge sends a box that reads exactly one of them; the page's
// own sentences are held to this table by a test of the UI that drives every press.
//
// Beside them, a kind of its own: the whispers, the view the Agents card moved to inside its frame on a press, which the
// page may say into the message box. The bridge never sends one: it takes it out of the box and keeps the view. They
// are made by the page's move, not by its sentences, and the same test of the UI reaches them by driving both moves.
//
// And the press stamp: the page puts every sentence it fills for a send into the box with a short mark after it, the
// press's own moment, and the bridge sends only a sentence whose stamp it never saw before, made within a minute of its
// own clock. The stamp's one form is here; the page makes it, and the same test of the UI reads every stamped press back.
//
// This file imports nothing, so the UI's tests can import it as it stands.

/** A ULID as the runtime writes one: 26 characters of Crockford's base 32, in capitals. */
const ulid = '[0-9A-HJKMNP-TV-Z]{26}'
const campaign = `cmp_${ulid}`

/** Words that stand for themselves, every character that means something in a pattern escaped. */
const words = (text: string): string => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

/**
 * One form per sentence a press can make, no two of them matching the same text, each with a name of its own that a log
 * line gives it. The two last are the Agents card's header buttons, the same words as the agents strip under the card.
 */
const forms: readonly (readonly [string, string])[] = [
  // Open on a row of Today, an Agent report or Needs you.
  ['open-approval', `Show the approval apr_${ulid} in the Needs you card\\.`],
  ['open-question', `Show the question dec_${ulid} in the Needs you card\\.`],
  // Review on an Agent report.
  ['review', `Show what waits in the agent ${campaign} in the Needs you card\\.`],
  // More in Needs you, in every agent or in one.
  ['more', words('Show the Needs you card.')],
  ['more-agent', `Show the Needs you card for the agent ${campaign}\\.`],
  // Go on the Start card.
  ['go-create', words('Go: create this agent as proposed.')],
  ['go-start', `Go: start the agent ${campaign}\\.`],
  // Refresh, each card by its own sentence.
  ['refresh-today', words('Show the Today card again.')],
  ['refresh-needs', words('Show the Needs you card again.')],
  ['refresh-start', words('Show the Start card again.')],
  ['refresh-agents', words('Show the Agents card again.')],
  ['refresh-report', `Show the Agent report of the agent ${campaign} again\\.`],
  ['refresh-needs-agent', `Show the Needs you card for the agent ${campaign} again\\.`],
  ['refresh-start-agent', `Show the Start card for the agent ${campaign} again\\.`],
  // More on the Agents card, for a status it can be asked for by name.
  ['agents-by-status', 'Show the Agents card for the status (?:draft|active|paused)\\.'],
  // New agent on the Agents card.
  ['new-agent', words('I want a new agent: a new campaign set up with me. Tell me where to begin.')],
  // The catalog's two cards: Refresh on the Plugins card, All plugins on the card of one entry. Neither carries a plugin's
  // id, which is the catalog's text and not the runtime's: no word of the catalog reaches a sentence.
  ['refresh-plugins', words('Show the Plugins card again.')],
  ['all-plugins', words('Show the Plugins card.')],
]

/**
 * The sentences a strip alone sends, from its button's own handler, which no card's page puts into the box: the bridge
 * never sends one. Install, under the card of one entry (the plugin strip): the person's yes to the plugin the last
 * Plugin card drawn shows. No id, and no word of the catalog: the agent knows which plugin by the card it drew, and asks
 * where it drew none or where another showed Install too.
 */
const stripForms: readonly (readonly [string, string])[] = [
  ['install-plugin', words('Install the plugin this card shows.')],
]

/** The whispers, by their form: the Agents card shows one agent's report, its id captured, or the list. */
const whisperForms: readonly (readonly [string, string])[] = [
  ['whisper-report', `The card shows the Agent report of the agent (${campaign})\\.`],
  ['whisper-list', words('The card shows the list of agents.')],
]

/**
 * What a line of the table is: a sentence the bridge sends, a whisper it takes out of the box unsent, or a sentence a
 * strip alone sends, which the bridge leaves in the box like any other text.
 */
export type SentenceKind = 'send' | 'whisper' | 'strip'

/** The whole table: each form whole, from the first character to the last, so nothing may stand before or after it. */
export const sentenceTable: readonly { readonly kind: SentenceKind; readonly name: string; readonly pattern: RegExp }[] = [
  ...forms.map(([name, form]) => ({ kind: 'send' as const, name, pattern: new RegExp(`^${form}$`) })),
  ...whisperForms.map(([name, form]) => ({ kind: 'whisper' as const, name, pattern: new RegExp(`^${form}$`) })),
  ...stripForms.map(([name, form]) => ({ kind: 'strip' as const, name, pattern: new RegExp(`^${form}$`) })),
]

/** An id of the runtime's shape inside a sentence: the one part of it a log line repeats. */
const carried = new RegExp(`(?:cmp|apr|dec)_${ulid}`)

/** The name of the form a text is exactly, and the id it carries, or null; null for a text that is no line of the table. */
export function formOf(text: string): { readonly name: string; readonly id: string | null } | null {
  const line = sentenceTable.find(each => each.pattern.test(text))
  if (line === undefined) return null
  return { name: line.name, id: carried.exec(text)?.[0] ?? null }
}

/** The sentences the bridge sends. */
export const cardSentences: readonly RegExp[] = sentenceTable.filter(line => line.kind === 'send').map(line => line.pattern)

/** The whispers. */
export const whisperSentences: readonly RegExp[] = sentenceTable
  .filter(line => line.kind === 'whisper')
  .map(line => line.pattern)

/** Whether a text is exactly one of the cards' closed sentences: nothing before it, nothing after it. */
export const isCardSentence = (text: string): boolean => cardSentences.some(pattern => pattern.test(text))

/** The sentences a strip alone sends. */
export const stripSentences: readonly RegExp[] = sentenceTable.filter(line => line.kind === 'strip').map(line => line.pattern)

/**
 * Whether a text is exactly one of the sentences this plugin sends as the person's: a card's, which the bridge sends and
 * the agents strip shares, or one a strip alone sends. Nothing before it, nothing after it.
 */
export const isPluginSentence = (text: string): boolean =>
  isCardSentence(text) || stripSentences.some(pattern => pattern.test(text))

/** The view of the Agents card a whisper names: one agent's report by its id, or the list. */
export type View = { readonly kind: 'agent'; readonly id: string } | { readonly kind: 'list' }

/** The view a text names where it is exactly one whisper, nothing before or after it; null for any other text. */
export function whisperView(text: string): View | null {
  const [report, list] = whisperSentences
  const agent = report?.exec(text)
  if (agent !== null && agent !== undefined && agent[1] !== undefined) return { kind: 'agent', id: agent[1] }
  return list?.test(text) === true ? { kind: 'list' } : null
}

/**
 * The press stamp: a space, a tilde, and the press's moment as the page's clock read it, in milliseconds since the epoch
 * (UTC), written in base 36 with small letters, eight characters, zeros in front. Plain characters a person can see, on
 * purpose: a host may strip a character nobody can see.
 */
const stamp = ' ~([0-9a-z]{8})'

/** A text that is exactly a closed sentence and its stamp, the sentence captured, then the stamp's eight characters. */
const stampedForm = new RegExp(`^(.+)${stamp}$`)

/** A stamp wherever it stands in a text, whatever stands before or after it. */
const stampAnywhere = new RegExp(stamp, 'g')

/** Every press stamp a text holds anywhere in it, by its eight characters, in the order they stand. */
export function stampsIn(text: string): readonly string[] {
  return [...text.matchAll(stampAnywhere)].flatMap(found => (found[1] === undefined ? [] : [found[1]]))
}

/** One of the cards' closed sentences with a stamp right after it, wherever it stands in a text. */
const pressAnywhere = new RegExp(`(?:${forms.map(([, form]) => form).join('|')})${stamp}`)

/**
 * Whether a text holds a press anywhere in it: one of the cards' closed sentences, a stamp right after it, whatever
 * stands before or after them. A tilde and eight small letters or digits with no such sentence before them is no press.
 */
export const holdsPress = (text: string): boolean => pressAnywhere.test(text)

/** Every such press in a text, its stamp captured. */
const pressesAnywhere = new RegExp(pressAnywhere.source, 'g')

/**
 * The stamps of the presses a text holds, by their eight characters, in the order they stand: a stamp right after one of
 * the cards' closed sentences, and never a tilde and eight small letters or digits with no such sentence before them.
 */
export function pressStampsIn(text: string): readonly string[] {
  return [...text.matchAll(pressesAnywhere)].flatMap(found => (found[1] === undefined ? [] : [found[1]]))
}

/** A stamped sentence read back: the closed sentence, its stamp's eight characters, and the moment they carry. */
export type Press = { readonly sentence: string; readonly stamp: string; readonly at: number }

/**
 * The press a text is exactly: one of the cards' closed sentences, then the stamp, nothing before, after or between; null
 * for any other text, a bare sentence and a stamped whisper included.
 */
export function pressOf(text: string): Press | null {
  const parts = stampedForm.exec(text)
  const sentence = parts?.[1]
  const stamp = parts?.[2]
  if (sentence === undefined || stamp === undefined || !isCardSentence(sentence)) return null
  return { sentence, stamp, at: Number.parseInt(stamp, 36) }
}
