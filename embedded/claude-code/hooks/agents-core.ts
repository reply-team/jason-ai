import type { JasonAgentsPresses } from '../types'

// The agents strip's rules, a plain core with no engine in it. A press sends one fixed sentence as the person's own
// message and does nothing else: no program, no file, nothing written in Jason. So the only rules here are which words,
// and when a press may send them.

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

/** What the model is told at its call. */
export function answerSentence(desktop: boolean): string {
  return desktop
    ? 'New agent and Refresh are under this call in Claude Code\'s desktop app: a press sends the person\'s own message, which you answer as if they had typed it. Say one sentence; the card shows the rest.'
    : 'This session is not open in Claude Code\'s desktop app, so no buttons are drawn under this call: the person asks in words for a new agent or for the Agents card again. Say one sentence; the card shows the rest.'
}
