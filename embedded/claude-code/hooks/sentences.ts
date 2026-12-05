// The cards' closed sentences, one table: every sentence a button of a card's page puts into the message box, by its
// form. Closed words, and ids of the runtime's shape (a prefix and a ULID of 26 uppercase Crockford characters), the
// same shape the page itself holds an id to. The composer bridge sends a box that reads exactly one of them; the page's
// own sentences are held to this table by a test of the UI that drives every press.
//
// Beside them, a kind of its own: the whispers, the view the Agents card moved to inside its frame on a press, which the
// page may say into the message box. The bridge never sends one: it takes it out of the box and keeps the view. They
// are made by the page's move, not by its sentences, and the same test of the UI reaches them by driving both moves.
//
// This file imports nothing, so the UI's tests can import it as it stands.

/** A ULID as the runtime writes one: 26 characters of Crockford's base 32, in capitals. */
const ulid = '[0-9A-HJKMNP-TV-Z]{26}'
const campaign = `cmp_${ulid}`

/** Words that stand for themselves, every character that means something in a pattern escaped. */
const words = (text: string): string => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

/**
 * One form per sentence a press can make, no two of them matching the same text. The two last are the Agents card's
 * header buttons, the same words as the agents strip under the card.
 */
const forms: readonly string[] = [
  // Open on a row of Today, an Agent report or Needs you.
  `Show the approval apr_${ulid} in the Needs you card\\.`,
  `Show the question dec_${ulid} in the Needs you card\\.`,
  // Review on an Agent report.
  `Show what waits in the agent ${campaign} in the Needs you card\\.`,
  // More in Needs you, in every agent or in one.
  words('Show the Needs you card.'),
  `Show the Needs you card for the agent ${campaign}\\.`,
  // Go on the Start card.
  words('Go: create this agent as proposed.'),
  `Go: start the agent ${campaign}\\.`,
  // Refresh, each card by its own sentence.
  words('Show the Today card again.'),
  words('Show the Needs you card again.'),
  words('Show the Start card again.'),
  words('Show the Agents card again.'),
  `Show the Agent report of the agent ${campaign} again\\.`,
  `Show the Needs you card for the agent ${campaign} again\\.`,
  `Show the Start card for the agent ${campaign} again\\.`,
  // More on the Agents card, for a status it can be asked for by name.
  'Show the Agents card for the status (?:draft|active|paused)\\.',
  // New agent on the Agents card.
  words('I want a new agent: a new campaign set up with me. Tell me where to begin.'),
]

/** The whispers, by their form: the Agents card shows one agent's report, its id captured, or the list. */
const whisperForms: readonly string[] = [
  `The card shows the Agent report of the agent (${campaign})\\.`,
  words('The card shows the list of agents.'),
]

/** What a line of the table is: a sentence the bridge sends, or a whisper it takes out of the box unsent. */
export type SentenceKind = 'send' | 'whisper'

/** The whole table: each form whole, from the first character to the last, so nothing may stand before or after it. */
export const sentenceTable: readonly { readonly kind: SentenceKind; readonly pattern: RegExp }[] = [
  ...forms.map(form => ({ kind: 'send' as const, pattern: new RegExp(`^${form}$`) })),
  ...whisperForms.map(form => ({ kind: 'whisper' as const, pattern: new RegExp(`^${form}$`) })),
]

/** The sentences the bridge sends. */
export const cardSentences: readonly RegExp[] = sentenceTable.filter(line => line.kind === 'send').map(line => line.pattern)

/** The whispers. */
export const whisperSentences: readonly RegExp[] = sentenceTable
  .filter(line => line.kind === 'whisper')
  .map(line => line.pattern)

/** Whether a text is exactly one of the cards' closed sentences: nothing before it, nothing after it. */
export const isCardSentence = (text: string): boolean => cardSentences.some(pattern => pattern.test(text))

/** The view of the Agents card a whisper names: one agent's report by its id, or the list. */
export type View = { readonly kind: 'agent'; readonly id: string } | { readonly kind: 'list' }

/** The view a text names where it is exactly one whisper, nothing before or after it; null for any other text. */
export function whisperView(text: string): View | null {
  const [report, list] = whisperSentences
  const agent = report?.exec(text)
  if (agent !== null && agent !== undefined && agent[1] !== undefined) return { kind: 'agent', id: agent[1] }
  return list?.test(text) === true ? { kind: 'list' } : null
}
