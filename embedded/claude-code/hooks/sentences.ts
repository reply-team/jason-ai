// The cards' closed sentences, one table: every sentence a button of a card's page puts into the message box, by its
// form. Closed words, and ids of the runtime's shape (a prefix and a ULID of 26 uppercase Crockford characters), the
// same shape the page itself holds an id to. The composer bridge sends a box that reads exactly one of them; the page's
// own sentences are held to this table by a test of the UI that drives every press.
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

/** The table: each form whole, from the first character to the last, so nothing may stand before or after it. */
export const cardSentences: readonly RegExp[] = forms.map(form => new RegExp(`^${form}$`))

/** Whether a text is exactly one of the cards' closed sentences: nothing before it, nothing after it. */
export const isCardSentence = (text: string): boolean => cardSentences.some(pattern => pattern.test(text))
