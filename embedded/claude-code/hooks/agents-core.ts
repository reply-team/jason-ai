import type { JasonAgentsPresses } from '../types'
import { isPluginSentence } from './sentences'

// The agents strip's rules, a plain core with no engine in it. A press sends one fixed sentence as the person's own
// message and does nothing else: no program, no file, nothing written in Jason. So the only rules here are which words,
// and when a press may send them. Beside them, the view following a message the plugin sent, which the composer bridge
// shares: which transcript row is that message, and how one move to it ends.

/** The sentence New agent sends: the skills answer it with the set-up that ends at the Start card. Fixed words only. */
export const NEW_AGENT_SENTENCE = 'I want a new agent: a new campaign set up with me. Tell me where to begin.'

/** The sentence Refresh sends: the Agents card's own server words answer it with the card again. Fixed words only. */
export const REFRESH_SENTENCE = 'Show the Agents card again.'

export type Act = 'new' | 'refresh'

export const actWords: Readonly<Record<Act, string>> = { new: 'New agent', refresh: 'Refresh' }
export const actSentence: Readonly<Record<Act, string>> = { new: NEW_AGENT_SENTENCE, refresh: REFRESH_SENTENCE }
/**
 * The words of the press itself, which make the turn it starts the person's (the engine's `consent`). They say only what
 * the strip knows: that its own button was pressed, never that a card was drawn above it.
 */
export const actConsent: Readonly<Record<Act, string>> = {
  new: 'The person pressed the "New agent" button on Jason’s agents strip.',
  refresh: 'The person pressed the "Refresh" button on Jason’s agents strip.',
}

/** The line over the buttons. */
export const LINE = 'A press sends its words as your message: New agent starts setting one up, Refresh draws this list again.'
/** Every surface but the desktop app's. */
export const NO_BUTTONS_HERE = 'No buttons are drawn here: ask the agent in words for a new agent, or for the Agents card again.'
export const NO_CALL = 'These buttons belonged to a call this session does not hold: ask for the Agents card again.'
export const STILL_WORKING = 'The agent is still working: press again once its turn has ended.'
export const NOT_SENT = 'It was not sent: ask the agent in words.'

/**
 * How long any press of the strip is held after the last one, by the engine's clock: the second click of a double
 * click, or one that lands on the other button, comes well inside it, so it sends one sentence, not two.
 */
export const agentsWaitMs = 1_000

/**
 * How long a press under way holds the strip, at most: past it the mark reads as free, so a submit that never
 * returned cannot hold the strip.
 */
export const busyLimitMs = 60_000

export type Presses = JasonAgentsPresses
export const noPresses: Presses = { began: 0, last: 0 }

const isMoment = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && value >= 0

/** The presses as stored, by their shape: anything but two moments reads as none. */
export function pressesFrom(value: unknown): Presses {
  if (typeof value !== 'object' || value === null) return noPresses
  const { began, last } = value as Record<string, unknown>
  return { began: isMoment(began) ? began : 0, last: isMoment(last) ? last : 0 }
}

/** Whether a press is under way at `now`: one began, not longer ago than the limit, and not by a later clock. */
export const isBusyAt = (began: number, now: number): boolean => began > 0 && now >= began && now - began < busyLimitMs

/**
 * One press at `now`, decided in the one guarded update that makes it. While another is under way it does nothing; by
 * a clock read as earlier than the strip's moment, a clock set back, it does nothing and its moment becomes the strip's,
 * so a press a second later acts; inside the wait it does nothing and changes nothing; past it, it acts and its moment
 * is the strip's and the one under way.
 */
export function pressAt(stored: unknown, now: number): { presses: Presses; acts: boolean; busy: boolean } {
  const presses = pressesFrom(stored)
  if (isBusyAt(presses.began, now)) return { presses, acts: false, busy: true }
  if (presses.last > 0 && now < presses.last) return { presses: { began: 0, last: now }, acts: false, busy: false }
  if (presses.last > 0 && now - presses.last < agentsWaitMs) return { presses, acts: false, busy: false }
  return { presses: { began: now, last: now }, acts: true, busy: false }
}

/** A press ended at `ended`: none is under way, and the wait runs from the later of its start and its end. */
export const pressEnded = (stored: unknown, ended: number): Presses => {
  const presses = pressesFrom(stored)
  return { began: 0, last: Math.max(presses.last, ended) }
}

/**
 * Whether a sentence may be sent now. A plugin's prompt waits for the session to be idle and then starts a turn of its
 * own, so one sent while a turn runs, or while the session waits on the person, would be queued behind it: a press
 * then sends nothing and says so. Where the session has said nothing of its state, the prompt still only waits for
 * idle, and is sent.
 */
export const maySendIn = (status: string | undefined): boolean => status === undefined || status === 'idle'

/**
 * The switch of the view following a press: on, once a press's sentence has entered, the press's own handler brings the
 * row of the message it sent into view, at the row's top. The host owns the transcript's scroll and may decline; off,
 * the view stays where it is, as before. Every part of it fails soft, and none of it changes or delays the press itself.
 */
export const REVEAL_SENT = true

/** How long a press waits, at most, after its sentence has entered, for the row of the message it sent to be drawn. */
export const revealWaitMs = 2_000

/** The plugin's own name, as the engine names the origin of a prompt it submitted. */
export const PLUGIN = 'jason'

/** How many rows of the plugin's sentences the watch keeps by id: enough for a long conversation, never unbounded. */
export const rowsKept = 500

/**
 * Whether a transcript row's props are a message this plugin submitted, saying exactly one of the cards' closed
 * sentences: the strip's two are among them, and so is every sentence the composer bridge sends.
 */
export function isSentRow(props: unknown): props is { readonly text: string } {
  if (typeof props !== 'object' || props === null) return false
  const { text, origin } = props as { readonly text?: unknown; readonly origin?: unknown }
  if (typeof text !== 'string' || !isPluginSentence(text)) return false
  if (typeof origin !== 'object' || origin === null) return false
  const { kind, name } = origin as { readonly kind?: unknown; readonly name?: unknown }
  return kind === 'plugin' && name === PLUGIN
}

/** One send's wait for the row of its message: the row's id once drawn, or null; `done` ends the wait either way. */
export type Expected = { readonly found: Promise<string | null>; readonly done: () => void }

/** The watch of the transcript's rows: a send's wait for its own row, and every row drawn. */
export type RowWatch = { readonly expect: (sentence: string) => Expected; readonly drawn: (requestId: unknown, props: unknown) => void }

/**
 * The rows of the plugin's sentences that the transcript has drawn, by id, and the one send waiting for its own: a press
 * of the strip, or a send of the composer bridge, one watch for both. A row is the send's only where it says the send's
 * sentence and was not drawn before the send began, so a row of the same words sent earlier, drawn again, is never taken
 * for it. A later send takes the wait over, whichever sent it; the earlier one ends empty.
 */
export function rowWatch(): RowWatch {
  const seen = new Set<string>()
  let waiting: { readonly sentence: string; readonly known: ReadonlySet<string>; readonly settle: (id: string | null) => void } | null = null
  return {
    expect(sentence) {
      waiting?.settle(null)
      let settle: (id: string | null) => void = () => {}
      const found = new Promise<string | null>(resolve => { settle = resolve })
      const entry = { sentence, known: new Set(seen), settle }
      waiting = entry
      return {
        found,
        done: () => {
          if (waiting === entry) waiting = null
          settle(null)
        },
      }
    },
    drawn(requestId, props) {
      if (typeof requestId !== 'string' || requestId === '' || !isSentRow(props)) return
      seen.delete(requestId)
      seen.add(requestId)
      for (const oldest of seen) {
        if (seen.size <= rowsKept) break
        seen.delete(oldest)
      }
      const entry = waiting
      if (entry === null || entry.known.has(requestId) || props.text !== entry.sentence) return
      waiting = null
      entry.settle(requestId)
    },
  }
}

/**
 * Why the engine kept the view where it was, in closed words: never its own text. Claude Code's desktop app answers a
 * move of a transcript row with `transcript not scrollable here`.
 */
export function refusalKind(deny: string): string {
  if (deny.startsWith('no-surface')) return 'no surface'
  if (deny.includes('not person-initiated')) return 'not person-initiated'
  if (deny.includes('the window moved meanwhile')) return 'the window moved meanwhile'
  if (deny.includes('transcript not scrollable here')) return 'transcript not scrollable here'
  return 'another reason'
}

/**
 * The debug log's lines of the view following a message the plugin sent, each in fixed words: the move made, the row not
 * drawn in time, a refusal (handed closed words alone), no such call in this Claude Code, a move that failed.
 */
export type FollowLines = {
  readonly followed: string
  readonly undrawn: string
  readonly refused: (kind: string) => string
  readonly unavailable: string
  readonly failed: string
}

/** The debug log's lines of the view following a press, in fixed words: nothing on screen, nothing told the model. */
export const revealLine = {
  followed: 'jason agents: the view followed the message a press sent.',
  undrawn: 'jason agents: the message a press sent was not drawn within two seconds; the view stays where it is.',
  refused: (kind: string): string => `jason agents: the view did not follow the message a press sent: ${kind}.`,
  unavailable: 'jason agents: this Claude Code has no way to move the view; it stays where it is.',
  failed: 'jason agents: moving the view to the message a press sent failed; it stays where it is.',
} as const

/**
 * The view following one sent message, with the engine's move passed in: the row's id once drawn or nothing once the
 * time is up, whichever comes first, then one move to that row. Answers the debug line saying how it ended, in `lines`
 * (the strip's own unless another sender's are given), and never rejects: a wait that fails is time up, a move the
 * engine has no call for (a TypeError) is no way to move the view, and any other throw is a move that failed.
 */
export async function followSent(
  found: Promise<string | null>,
  timeUp: Promise<unknown>,
  move: (requestId: string) => Promise<unknown>,
  lines: FollowLines = revealLine,
): Promise<string> {
  const requestId = await Promise.race([found.catch(() => null), timeUp.then(() => null, () => null)])
  if (requestId === null) return lines.undrawn
  try {
    const moved = await move(requestId)
    const deny = typeof moved === 'object' && moved !== null ? (moved as { readonly deny?: unknown }).deny : undefined
    return typeof deny === 'string' ? lines.refused(refusalKind(deny)) : lines.followed
  } catch (error) {
    return error instanceof TypeError ? lines.unavailable : lines.failed
  }
}

/** What the model is told at its call. */
export function answerSentence(desktop: boolean): string {
  return desktop
    ? 'New agent and Refresh are under this call in Claude Code\'s desktop app: a press sends the person\'s own message, which you answer as if they had typed it. Say one sentence; the card shows the rest.'
    : 'This session is not open in Claude Code\'s desktop app, so no buttons are drawn under this call: the person asks in words for a new agent or for the Agents card again. Say one sentence; the card shows the rest.'
}
