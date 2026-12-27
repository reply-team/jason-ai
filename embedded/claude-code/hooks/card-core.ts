import { CARDS_SERVER_PREFIX } from './bridge-core'
import { soleText } from './plugin-core'
import { stripSentences } from './sentences'

// The card strip's words and rules, a plain core with no engine in it: which of a card's buttons stand under it, and the
// one closed sentence each sends as the person's own message. What stands there is read from the card's call: which card
// it is, the arguments it was called with, and its summary, the one part of the answer a hook is given in Claude Code's
// desktop app. When a press may send is the agents strip's rule (`agents-core.ts`), shared.

/** The cards a strip may stand under, by the cards' tools. */
export type CardName = 'today' | 'agent' | 'needs' | 'start' | 'agents' | 'plugins' | 'plugin'

const cardOf: Readonly<Record<string, CardName>> = {
  show_today: 'today',
  show_agent: 'agent',
  show_needs: 'needs',
  show_start: 'start',
  show_agents: 'agents',
  show_plugins: 'plugins',
  show_plugin: 'plugin',
}

/** The card a tool draws, by the tool's full name; null for any other tool. */
export const cardFrom = (tool: string): CardName | null =>
  tool.startsWith(CARDS_SERVER_PREFIX) ? (cardOf[tool.slice(CARDS_SERVER_PREFIX.length)] ?? null) : null

/** Each sentence of the strip by its name in the table of `sentences.ts`, `{id}` an agent's id, `{status}` a status. */
const templates = {
  review: 'Show what waits in the agent {id} in the Needs you card.',
  more: 'Show the Needs you card.',
  'go-create': 'Go: create this agent as proposed.',
  'go-start': 'Go: start the agent {id}.',
  'refresh-today': 'Show the Today card again.',
  'refresh-needs': 'Show the Needs you card again.',
  'refresh-start': 'Show the Start card again.',
  'refresh-report': 'Show the Agent report of the agent {id} again.',
  'refresh-needs-agent': 'Show the Needs you card for the agent {id} again.',
  'refresh-start-agent': 'Show the Start card for the agent {id} again.',
  'agents-by-status': 'Show the Agents card for the status {status}.',
  'refresh-plugins': 'Show the Plugins card again.',
  'all-plugins': 'Show the Plugins card.',
} as const

export type ActName = keyof typeof templates

/** Every act of the strip, by name. */
export const actNames = Object.keys(templates) as readonly ActName[]

/** One button: which sentence it sends, the agent's id or the status in it, null for a sentence of fixed words, and its words. */
export type CardAct = { readonly name: ActName; readonly value: string | null; readonly words: string }

/** An agent's id, as the runtime writes one: its prefix and 26 characters of Crockford's base 32, in capitals. */
const CAMPAIGN = /^cmp_[0-9A-HJKMNP-TV-Z]{26}$/

/**
 * The sentence an act sends, or null where there is none to send: the value stands only where the sentence takes one, and
 * the whole is held to the table, so an id or a status of any other shape sends nothing.
 */
export function sentenceOfAct(name: string, value: unknown): string | null {
  if (!Object.hasOwn(templates, name)) return null
  const template: string = templates[name as ActName]
  const takes = /\{(?:id|status)\}/.test(template)
  if (takes ? typeof value !== 'string' : value !== null) return null
  const sentence = template.replace(/\{(?:id|status)\}/, () => String(value))
  return stripSentences.some(pattern => pattern.test(sentence)) ? sentence : null
}

/** Whether an act is a Go: sent once for a Start card's call, and only from under the last one. */
export const isGo = (name: string): boolean => name === 'go-create' || name === 'go-start'

/** What waits, as every card's summary says it (`CardFacts.NeedsSentence`): each count, with a plus past its page. */
const WAITS = /(?:(\d+)(\+?) approvals?)?(?: and )?(?:(\d+)(\+?) questions?)? waits? for your decision/

/** How many items wait by a summary, every further page counted as one more than it says; 0 where it names none. */
function waiting(summary: string): number {
  const said = WAITS.exec(summary)
  if (said === null) return 0
  const [, approvals, approvalsMore, questions, questionsMore] = said
  return Number(approvals ?? 0) + Number(questions ?? 0) + (approvalsMore === '+' || questionsMore === '+' ? rowsListed + 1 : 0)
}

/** How many waiting items a Needs you card lists as rows in the conversation, beside the one it opened. */
const rowsListed = 10

/**
 * The start of a Start card's summary where its agent can be started now: a draft with a connected provider, named by its
 * plugin's id, and an account that can send. A test of the CLI holds it to the summary the server writes, so Go stands
 * exactly where the server tells the agent that the person presses it.
 */
export const STARTABLE_SUMMARY =
  'Start: the agent {id} is draft. Before Go: a provider is connected ({plugin}); an account can send; the draft is on record. Next: the person presses Go under the card.'

/** Whether a Start card's summary begins, to the character, as the server's does for this agent once it can be started. */
function startable(summary: string, id: string): boolean {
  const [before = '', after = ''] = STARTABLE_SUMMARY.replace('{id}', id).split('{plugin}')
  if (!summary.startsWith(before)) return false
  const rest = summary.slice(before.length)
  const end = rest.indexOf(')')
  return end > 0 && /^[a-z][a-z0-9-]{1,63}$/.test(rest.slice(0, end)) && rest.slice(end).startsWith(after)
}

/**
 * The sentence an Agents card's summary ends with where a status has more agents than the card lists, `{statuses}` those
 * statuses, a comma and a space between them: More stands for each. A test of the CLI holds it to the server's.
 */
export const MORE_BY_STATUS = 'The card lists only part of the agents of the status {statuses}; the buttons under the card list one of them.'

function statusesBeyond(summary: string): readonly string[] {
  const [before = '', after = ''] = MORE_BY_STATUS.split('{statuses}')
  const at = summary.lastIndexOf(before)
  if (at < 0) return []
  const rest = summary.slice(at + before.length)
  const end = rest.indexOf(after)
  return end < 0 ? [] : rest.slice(0, end).split(', ').filter(each => sentenceOfAct('agents-by-status', each) !== null)
}

/** A plain object, as JSON carries one; null for anything else. */
const bagOf = (value: unknown): Readonly<Record<string, unknown>> | null =>
  typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null

/**
 * The summary of a card's answer, whichever form of it the engine hands a hook: the summary alone, as Claude Code's desktop
 * app keeps the call; the card's data as JSON text; or the MCP result whole, with its `structuredContent`. Only the
 * `summary` of that data is taken, never a row or any other text in it. Empty where there is none to read.
 */
function summaryOf(record: unknown): string {
  const whole = bagOf(bagOf(record)?.['structuredContent'])
  const text = whole === null ? soleText(record) : null
  let data = whole
  if (text?.startsWith('{') === true) {
    try {
      data = bagOf(JSON.parse(text))
    } catch {
      return ''
    }
  } else if (text !== null) return text
  const summary = data?.['summary']
  return typeof summary === 'string' ? summary : ''
}

/** An argument of a card's call as its server reads it: text with the space around it taken off, null for none or blank. */
const given = (value: unknown): string | null => (typeof value === 'string' && value.trim() !== '' ? value.trim() : null)

/**
 * The buttons under a card, from its call's arguments and the record of its answer; none for an agent's id of another
 * shape. Refresh and New agent of the Agents card are the agents strip's, Install the plugin strip's, and what decides an
 * item the decide strip's: none of them is drawn here a second time.
 */
export function actsOf(card: CardName, args: Readonly<Record<string, unknown>>, record: unknown): readonly CardAct[] {
  const summary = summaryOf(record)
  const id = given(args['campaign_id'])
  if (id !== null && !CAMPAIGN.test(id)) return []
  const act = (name: ActName, words: string, value: string | null = null): CardAct => ({ name, value, words })
  switch (card) {
    case 'today':
      return [act('more', 'Needs you'), act('refresh-today', 'Refresh')]
    case 'agent':
      return id === null ? [] : [...(waiting(summary) > 0 ? [act('review', 'Review', id)] : []), act('refresh-report', 'Refresh', id)]
    case 'needs':
      return [id === null ? act('refresh-needs', 'Refresh') : act('refresh-needs-agent', 'Refresh', id)]
    case 'start': {
      if (id !== null) return [...(startable(summary, id) ? [act('go-start', 'Go', id)] : []), act('refresh-start-agent', 'Refresh', id)]
      const proposed = ['who', 'offer', 'written_as', 'channels'].some(each => given(args[each]) !== null)
      return [...(proposed ? [act('go-create', 'Go')] : []), act('refresh-start', 'Refresh')]
    }
    case 'agents':
      return statusesBeyond(summary).map(status => act('agents-by-status', `More ${status}`, status))
    case 'plugins':
      return [act('refresh-plugins', 'Refresh')]
    case 'plugin':
      return [act('all-plugins', 'All plugins')]
  }
}

/**
 * Whether more waits than a Needs you card lists, by its summary: the rows and the item it opened. No button brings the
 * rest, since the card asked for again lists the same ones, so the strip's line says to ask for them in words.
 */
export function leavesSome(card: CardName, record: unknown): boolean {
  const summary = summaryOf(record)
  const opened = / (?:apr|dec)_[0-9A-HJKMNP-TV-Z]{26} is shown/.test(summary) ? 1 : 0
  return card === 'needs' && waiting(summary) - opened > rowsListed
}

/** What the line adds where more waits than the card lists. */
const REST = ' More waits than this card lists: ask the agent for the rest in words.'

/**
 * The words of the press itself, which make the turn it starts the person's (the engine's `consent`): only which button of
 * the strip was pressed.
 */
export const consentOf = (words: string): string => `The person pressed the "${words}" button on Jason’s card strip.`

/** What a press of each act does, as the line over the buttons says it. */
const does: Readonly<Record<ActName, string>> = {
  review: 'Review shows what waits in the agent this card was drawn for',
  more: 'Needs you shows what waits for your decision',
  'go-create': 'Go is your yes to creating the agent proposed here',
  'go-start': 'Go is your yes to starting the agent {value}',
  'refresh-today': 'Refresh draws this card again',
  'refresh-needs': 'Refresh draws this card again',
  'refresh-start': 'Refresh draws this card again',
  'refresh-report': 'Refresh draws the report of the agent this card was drawn for again',
  'refresh-needs-agent': 'Refresh draws this card again',
  'refresh-start-agent': 'Refresh draws this card again',
  'agents-by-status': '{words} lists the {value} agents',
  'refresh-plugins': 'Refresh draws this card again',
  'all-plugins': 'All plugins shows the Plugins card',
}

/** The line over the buttons: what a press of each does, in plain words, and where more waits, how to ask for it. */
export const lineOf = (acts: readonly CardAct[], rest: boolean): string =>
  `A press sends its words as your message: ${acts.map(act => does[act.name].replace('{words}', act.words).replace('{value}', act.value ?? '')).join(', ')}.${rest ? REST : ''}`

/** Every surface but the desktop app's. */
export const NO_BUTTONS_HERE = 'No buttons are drawn here: tell the agent in words what to show or do next.'
/** The last card's call failed, or the card has no button of this strip's, or none was drawn. */
export const NO_ACTS = 'No buttons here: the last card drawn has none for this strip. Tell the agent in words what you want.'
export const NO_CALL = 'These buttons belonged to a call this session does not hold: ask for the card again.'
/** Go under a Start card that is not the last one drawn: nothing is sent. */
export const LATER_START = 'This is no longer the last Start card, so Go was not sent. Ask the agent to show the Start card again.'
/** Go pressed again under a Start card whose Go was sent: nothing is sent. */
export const GO_SENT = 'Go was already sent for this card. Ask the agent to show the Start card again to send another.'

/**
 * What every strip's answer ends with, the last thing the model reads before it chooses its next step. Where buttons stand,
 * a further tool call would fold the strip into a run and hide them; where none do, it is not said that they stand.
 */
export const closing = (drawn: boolean): string => drawn
  ? ' The buttons stand under the card now: let this be the turn\'s last tool call, since a further one hides them. Only another card the person asked for comes next, with its own strip. End with a short line of text to the person; the card shows the rest.'
  : ' End with a short line of text to the person; the card shows the rest.'

/** What the strip of each card draws of the card's own, as the model is told of it where it is missing. */
const ownOf: Readonly<Partial<Record<CardName, readonly [string, string]>>> = {
  start: ['Go and Refresh are', 'Start'],
  needs: ['Refresh is', 'Needs you'],
  agents: ['More for a status is', 'Agents'],
  plugin: ['All plugins is', 'Plugin'],
}

/** What a strip's answer says where another card was asked for between its card and its call: what is missing, and how it comes back. */
export function notHere(card: CardName): string {
  const [what, name] = ownOf[card] ?? ['The card\'s own buttons are', 'last']
  return ` ${what} not drawn here, because another card was asked for after the ${name} card: show the ${name} card again, then call this tool.`
}

/** What another strip's answer adds for the card's own buttons in its row; nothing where none are drawn. */
export const alsoHere = (acts: readonly CardAct[], desktop: boolean): string => !desktop || acts.length === 0 ? ''
  : ` ${acts.map(act => act.words).join(', ')} ${acts.length === 1 ? 'is' : 'are'} under this call too: a press sends the person's own message, which you answer as if they had typed it.`

/** What the model is told at its call: which buttons stand under it, or why none is drawn. */
export function answerSentence(desktop: boolean, acts: readonly CardAct[]): string {
  if (!desktop) return 'This session is not open in Claude Code\'s desktop app, so no buttons are drawn under this call: the person says in words what they want next.' + closing(false)
  if (acts.length === 0) return 'The last card drawn has no button for this strip, so none is drawn under this call: the person says in words what they want next.' + closing(false)
  return `${acts.map(act => act.words).join(', ')} ${acts.length === 1 ? 'is' : 'are'} under this call in Claude Code's desktop app: a press sends the person's own message, which you answer as if they had typed it.${closing(true)}`
}
