// The plugin strip's words and its one rule of what it draws, a plain core with no engine in it and no import, so the
// UI's tests can hold the rule to the card's page as it stands. A press sends one fixed sentence as the person's own
// message and does nothing else; when a press may send is the agents strip's rule (`agents-core.ts`), shared.

/** The Plugin card's tool by its full name, as Claude Code names a plugin's server: plugin jason, server jason. */
export const PLUGIN_CARD_TOOL = 'mcp__plugin_jason_jason__show_plugin'

/**
 * The sentence Install sends, with `{id}` where the plugin's id stands: the person's yes to installing the plugin the card
 * above the strip shows, named by its id. The id is the one word of the card it carries, read only from the summary the
 * server writes where the card offers Install and held to an id's shape (`installIdOf`); no other word of the catalog, its
 * name, description or publisher, ever enters it.
 */
export const INSTALL_SENTENCE = 'Install the plugin {id}.'

/** The button's words. */
export const INSTALL_WORDS = 'Install'

/**
 * The words of the press itself, which make the turn it starts the person's (the engine's `consent`). They say only that
 * the strip's own button was pressed; which plugin, the sentence says.
 */
export const INSTALL_CONSENT = 'The person pressed the "Install" button on Jason’s plugin strip.'

/** The line over the button. */
export const LINE = 'A press sends its words as your message: Install asks the agent to install the plugin this card shows.'
/** Every surface but the desktop app's. */
export const NO_BUTTONS_HERE = 'No button is drawn here: tell the agent in words whether to install the plugin.'
/** The last Plugin card drawn before the call offers no Install, or none was drawn. */
export const NO_INSTALL = 'No Install here: the last Plugin card drawn offers none. Tell the agent in words what you want.'
/** A press under a strip whose Plugin card is not the last drawn: nothing is sent, and the way back is the card shown again or words. */
export const LATER_CARD = "This is no longer the last Plugin card. Ask the agent to show this plugin's card again, or tell it in words which plugin to install."
export const NO_CALL = 'This button belonged to a call this session does not hold: ask for the plugin\'s card again.'

/** A plain object, as JSON carries one; null for anything else. */
const objectOf = (value: unknown): Readonly<Record<string, unknown>> | null =>
  typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null

/**
 * The summary the card's server writes for the card of one plugin exactly where it offers Install in a host that draws the
 * card's page, whole, with `{id}` where the plugin's id stands: a ready plugin of Jason's own, with the line that installs
 * it, known not to be placed here. It carries no word of the catalog but the id. A test of the CLI holds it equal to the
 * summary the server writes.
 */
export const OFFERED_SUMMARY =
  '{id} is ready and one of Jason\'s own: `jason plugin install {id}` places it where this release publishes it. It is not placed here. Right after this card, call mcp__jason__plugin so the person can install it with one press under the card. That press sends the sentence "Install the plugin {id}." as the person\'s message: that sentence names {id} and is the person\'s yes to installing it, whatever other Plugin cards showed, so install it with no question. Where the person\'s own words name no plugin while Plugin cards drawn in the conversation showed Install for more than one plugin, ask which plugin, naming those the cards showed, and install nothing before the answer. Call mcp__jason__plugin alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides its buttons. Only another card the person asked for comes next, with its own call of its strip, be it the same tool. End with a short line of text to the person. The card installs nothing.'

/** What a plugin's id is, as the catalog holds every entry to (`PluginIds` of the runtime): no space, no word of prose. */
const PLUGIN_ID = /^[a-z][a-z0-9-]{1,63}$/

/** The sentence Install sends for the plugin `id`, or null where `id` is not of an id's shape: then nothing is sent. */
export function installSentenceOf(id: unknown): string | null {
  return typeof id === 'string' && PLUGIN_ID.test(id) ? INSTALL_SENTENCE.split('{id}').join(id) : null
}

/** Whether a Plugin card's facts offer Install, by the rule the card's page reads them by: its fields, never its words. */
function factsOffer(card: Readonly<Record<string, unknown>>): boolean {
  const plugin = objectOf(card['plugin'])
  if (card['card'] !== 'plugin' || plugin === null) return false
  const id = plugin['id']
  const line = plugin['install_command']
  return typeof id === 'string' && id !== '' && plugin['state'] === 'ready' && plugin['official'] === true
    && typeof line === 'string' && line !== '' && card['placed'] === false
}

/** A card's facts written as JSON text, or null for text that is none. */
function factsIn(text: string): Readonly<Record<string, unknown>> | null {
  if (!text.startsWith('{')) return null
  try {
    return objectOf(JSON.parse(text))
  } catch {
    return null
  }
}

/**
 * Whether a summary is, whole, the one the server writes where the card offers Install: the id read at its fixed start and
 * held to an id's shape, and the text equal to `OFFERED_SUMMARY` for that id, to the character. Never a search in the text:
 * a summary cut short, reordered or with anything beside it offers none.
 */
function summaryOffers(text: string): string | null {
  const id = text.slice(0, Math.max(text.indexOf(' '), 0))
  return PLUGIN_ID.test(id) && text === OFFERED_SUMMARY.split('{id}').join(id) ? id : null
}

/** The one text of a record: itself where it is text, or its one block where it is a list of exactly one text block. */
export function soleText(record: unknown): string | null {
  if (typeof record === 'string') return record
  if (!Array.isArray(record) || record.length !== 1) return null
  const block = objectOf(record[0])
  return block?.['type'] === 'text' && typeof block['text'] === 'string' ? block['text'] : null
}

/**
 * Whether a Plugin card's answer offers Install, read from what a `tool.call` hook is given of it: the engine's record of
 * the call, never the MCP result whole, whose `structuredContent` Claude Code keeps aside. In its desktop app, which draws
 * the card's page, the record is one text block, the summary alone, and Install is offered only where that summary is,
 * whole, the one the server writes where the card offers it (`OFFERED_SUMMARY`), which the server writes by the rule below.
 * In a host that draws no page the record is the card's facts as JSON text, read by their fields by the rule the card's
 * page reads them by (`offersInstall` in `ui/src/cards/plugins-view.ts`, held equal to this one by a test of the UI): a
 * ready plugin of Jason's own, with the line that installs it, known not to be placed here. A result handed whole, with its
 * `structuredContent`, is read by that rule too. Anything else, a refusal, the runtime unread, a record of another shape
 * or no answer the strip can read, offers none.
 */
export function installOf(record: unknown): boolean {
  const whole = objectOf(objectOf(record)?.['structuredContent'])
  if (whole !== null) return factsOffer(whole)
  const text = soleText(record)
  if (text === null) return false
  const facts = factsIn(text)
  return facts !== null ? factsOffer(facts) : summaryOffers(text) !== null
}

/**
 * The id of the plugin whose Install a strip may draw and send, read from the same record: only where it is the desktop
 * app's, one text block that is, whole, the summary the server writes where the card offers Install, and only the id read
 * at its start and held to an id's shape. Facts, a result handed whole, or anything else give none, whatever they offer:
 * the id that goes into the person's message comes from that one exact match or from nowhere, so no Install is drawn.
 */
export function installIdOf(record: unknown): string | null {
  const text = typeof record === 'object' && record !== null && !Array.isArray(record) ? null : soleText(record)
  return text === null ? null : summaryOffers(text)
}

/** What the model is told at its call: where Install stands, or why none is drawn. */
export function answerSentence(desktop: boolean, install: boolean, plugin: string | null = null): string {
  const sentence = installSentenceOf(plugin)
  if (!desktop) {
    // What the last card offered is said here too, and the sentence a press would send where the strip holds its plugin's
    // id, so what the strip recorded of it can be read outside the desktop app.
    const would = sentence === null ? '' : ` (in the desktop app its press would send "${sentence}")`
    const offered = install ? `the last Plugin card drawn offers Install${would}` : 'the last Plugin card drawn offers no Install'
    return `This session is not open in Claude Code's desktop app, so no button is drawn under this call, and ${offered}: the person says in words whether to install.`
  }
  return sentence !== null
    ? `Install is under this call in Claude Code's desktop app: a press sends the person's own message "${sentence}", which you answer as the card's summary says.`
    : 'The last Plugin card drawn offers no Install, so no Install is drawn under this call: the person says in words what they want.'
}
