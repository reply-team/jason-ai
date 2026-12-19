// The plugin strip's words and its one rule of what it draws, a plain core with no engine in it and no import, so the
// UI's tests can hold the rule to the card's page as it stands. A press sends one fixed sentence as the person's own
// message and does nothing else; when a press may send is the agents strip's rule (`agents-core.ts`), shared.

/** The Plugin card's tool by its full name, as Claude Code names a plugin's server: plugin jason, server jason. */
export const PLUGIN_CARD_TOOL = 'mcp__plugin_jason_jason__show_plugin'

/**
 * The sentence Install sends: the person's yes to the plugin the last Plugin card drawn shows. Fixed words only, no id and
 * no word of the catalog; the card's summary and the skill tell the agent when it is that yes, and to ask which plugin
 * where it is not.
 */
export const INSTALL_SENTENCE = 'Install the plugin this card shows.'

/** The button's words. */
export const INSTALL_WORDS = 'Install'

/**
 * The words of the press itself, which make the turn it starts the person's (the engine's `consent`). They say only what
 * the strip knows: that its own button was pressed, never which plugin.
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
 * Whether a Plugin card's answer offers Install, read from its result's `structuredContent` by the rule the card's page
 * reads it by (`offersInstall` in `ui/src/cards/plugins-view.ts`, held equal to this one by a test of the UI): a ready
 * plugin of Jason's own, with the line that installs it, known not to be placed here. Anything else, a refusal, the
 * runtime unread or no answer the strip can read, offers none.
 */
export function installOf(result: unknown): boolean {
  const card = objectOf(objectOf(result)?.['structuredContent'])
  const plugin = objectOf(card?.['plugin'])
  if (card?.['card'] !== 'plugin' || plugin === null) return false
  const id = plugin['id']
  const line = plugin['install_command']
  return typeof id === 'string' && id !== '' && plugin['state'] === 'ready' && plugin['official'] === true
    && typeof line === 'string' && line !== '' && card['placed'] === false
}

/** What the model is told at its call: where Install stands, or why none is drawn. */
export function answerSentence(desktop: boolean, install: boolean): string {
  if (!desktop) {
    return 'This session is not open in Claude Code\'s desktop app, so no button is drawn under this call: the person says in words whether to install. Say one sentence; the card shows the rest.'
  }
  return install
    ? `Install is under this call in Claude Code's desktop app: a press sends the person's own message "${INSTALL_SENTENCE}", which you answer as the card's summary says. Say one sentence; the card shows the rest.`
    : 'The last Plugin card drawn offers no Install, so no button is drawn under this call: the person says in words what they want. Say one sentence; the card shows the rest.'
}
