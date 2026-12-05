import { isCardSentence } from './sentences'

// The composer bridge's rules, a plain core with no engine in it. A card's page has no way to send a message: its
// buttons put one of Jason's closed sentences into the message box, unsent. While a card was drawn lately in this
// session, the bridge reads the box on a timer, and where a change no act of the person's explains left it reading
// exactly one of those sentences, empties it and sends that sentence as the person's own words. Everything else in the
// box is left alone.

/** The prefix of every tool of the cards' server, as Claude Code names a plugin's server: plugin jason, server jason. */
export const CARDS_SERVER_PREFIX = 'mcp__plugin_jason_jason__'

/** The cards' tools, each by its full name: a call of any of them arms the bridge. */
export const CARD_TOOLS: readonly string[] = ['show_today', 'show_agent', 'show_agents', 'show_needs', 'show_start']
  .map(name => `${CARDS_SERVER_PREFIX}${name}`)

/** How long the bridge stays armed after the last card's call or the last bridged send, by the engine's clock. */
export const armedForMs = 600_000

/** How often the box is read while armed. */
export const pollMs = 300

/** At most one bridged send in this long. */
export const sendGapMs = 1_000

/** How long one read of the box holds the next, at most: past it a read that never returned cannot hold the bridge. */
export const tickLimitMs = 60_000

/**
 * What the bridge knows. `seen` is the box's text as the bridge last accounted for it: by an act of the person's (a
 * key, a recall from history, an undo), by a read, or by the bridge's own act. Only a text that differs from it is a
 * fresh fill, so a text is never sent twice, and a text the person put there is never sent.
 */
export type Bridge = {
  /** When the bridge was armed, by the last card's call or the last bridged send; null while disarmed. */
  readonly armedAt: number | null
  /** The box's text as last accounted for; null before the bridge was first armed. */
  readonly seen: string | null
  /** When the last bridged send was made; 0 for none. */
  readonly sentAt: number
  /** How many changes to the box an event reported: a read during which one came acts on nothing. */
  readonly changes: number
}

export const disarmed: Bridge = { armedAt: null, seen: null, sentAt: 0, changes: 0 }

/** Whether the bridge is armed at `now`: armed, not ten minutes ago or longer, and not by a later clock. */
export const isArmedAt = (bridge: Bridge, now: number): boolean =>
  bridge.armedAt !== null && now >= bridge.armedAt && now - bridge.armedAt < armedForMs

/**
 * A card's tool was called at `now`, with the box reading `box`. Armed for ten minutes from now; where the bridge was
 * not armed, what the box holds now is accounted for, so a sentence already standing there is never sent: only a fill
 * made while the bridge is armed is.
 */
export const armed = (bridge: Bridge, now: number, box: string): Bridge =>
  isArmedAt(bridge, now) ? { ...bridge, armedAt: now } : { ...bridge, armedAt: now, seen: box }

/**
 * Who changed the box, as the engine stamps it: `edit` for a key the person typed or a paste (`prompt.edit`), else
 * the kind `prompt.change` carries.
 */
export type ChangeKind = 'edit' | 'history' | 'clear' | 'undo' | 'plugin' | 'app' | 'engine' | (string & {})

/**
 * The box changed by an act the engine reported. The text it left is accounted for and never sent: a key the person
 * typed, an entry recalled from history, an undo, a clear, a draft the engine put back (a sentence the bridge sent may
 * come back that way after a Stop), another plugin's fill and the bridge's own. One kind is left out: `app`, a remote
 * surface's composer changed by the app's hand, which is where a card's fill would be reported should it ever be.
 */
export const changedBy = (bridge: Bridge, kind: ChangeKind, text: string): Bridge =>
  kind === 'app' ? bridge : { ...bridge, seen: text, changes: bridge.changes + 1 }

/** What one read of the box comes to. */
export type Tick =
  /** The bridge is no longer armed: its timer is cancelled. */
  | { readonly act: 'disarm'; readonly bridge: Bridge }
  /** Nothing is sent. */
  | { readonly act: 'none'; readonly bridge: Bridge }
  /** The box is emptied, then the sentence sent. */
  | { readonly act: 'send'; readonly bridge: Bridge; readonly sentence: string }

/**
 * One read of the box at `now`: it read `box`, and `changes` events had been counted when the read began. A sentence
 * is sent only where all of these hold: the bridge is armed; no event came during the read; the box differs from the
 * text last accounted for, so it is a fill nothing explained; it reads exactly one closed sentence, nothing before or
 * after it; and no bridged send was made in the last second (inside it the fill waits for a later read, unaccounted).
 */
export function tickAt(bridge: Bridge, now: number, box: string, changes: number): Tick {
  if (!isArmedAt(bridge, now)) return { act: 'disarm', bridge: { ...bridge, armedAt: null } }
  if (bridge.changes !== changes || box === bridge.seen) return { act: 'none', bridge }
  if (!isCardSentence(box)) return { act: 'none', bridge: { ...bridge, seen: box } }
  if (bridge.sentAt > 0 && (now < bridge.sentAt || now - bridge.sentAt < sendGapMs)) return { act: 'none', bridge }
  return { act: 'send', bridge: { ...bridge, seen: box, sentAt: now, armedAt: now }, sentence: box }
}

/**
 * The bridge's fill emptying the box came back. Only a box that took the empty text is sent; one that did not (a
 * dialog holds the keys, a hook kept it out, no app answered) keeps its sentence, which stays accounted for: the
 * person presses Enter, as before the bridge.
 */
export const emptied = (bridge: Bridge, filled: { readonly isFilled: boolean; readonly text: string } | null): Bridge =>
  filled !== null && filled.isFilled ? { ...bridge, seen: filled.text } : bridge

/** The send failed and the sentence was filled back: it stays accounted for, so it is not sent again from there. */
export const putBack = (bridge: Bridge, sentence: string): Bridge => ({ ...bridge, seen: sentence })

/** Whether a read may begin at `now`: none under way, or the one under way began past the limit or by a later clock. */
export const mayTickAt = (began: number, now: number): boolean => began === 0 || now < began || now - began >= tickLimitMs

/** Whether a send came back as entered: neither refused by the engine nor dropped on its way. */
export const wasSent = (result: { readonly drop?: string | undefined } | null): boolean =>
  result !== null && result.drop === undefined
