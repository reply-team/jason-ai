import { formOf, isCardSentence, whisperView } from './sentences'
import type { View } from './sentences'

// The composer bridge's rules, a plain core with no engine in it. A card's page has no way to send a message: its
// buttons put one of Jason's closed sentences into the message box, unsent. While a card was drawn lately in this
// session, the bridge reads the box on a timer, and where a change no act of the person's explains left it reading
// exactly one of those sentences, empties it and sends that sentence as the person's own words: one sentence for each
// card's call, only while the session is idle (while the agent works the sentence waits in the box, unsent), and none
// after the person's Stop. A Go is sent only after a Start card's call, and only the one that call allows. Where the fill
// replaced the person's draft, the draft is put back after the send; where it appended the sentence to a draft, nothing
// is sent. Everything else in the box is left alone. A whisper, the view the Agents card moved to on a press, is taken
// out of the box and never sent, after a Stop too, until the ten minutes are over: the bridge keeps the view, and hands
// it to the model with the person's next prompt while the Agents card is fresh. Every outcome is one fixed line of the
// debug log, led by `jason bridge:`.

/** The prefix of every tool of the cards' server, as Claude Code names a plugin's server: plugin jason, server jason. */
export const CARDS_SERVER_PREFIX = 'mcp__plugin_jason_jason__'

/** The cards' tools, each by its full name: a call of any of them arms the bridge. */
export const CARD_TOOLS: readonly string[] = ['show_today', 'show_agent', 'show_agents', 'show_needs', 'show_start']
  .map(name => `${CARDS_SERVER_PREFIX}${name}`)

/** The Start card's tool: the one card whose call allows a Go. */
export const START_TOOL = `${CARDS_SERVER_PREFIX}show_start`

/** Go on a Start card that named no agent: the agent proposed is created. */
const CREATE_GO = 'Go: create this agent as proposed.'

/** Go on a Start card that named an agent: that agent is started. */
const startGo = (campaignId: string): string => `Go: start the agent ${campaignId}.`

/** Whether a sentence is a Go, by the words every Go of the table begins with. */
const isGo = (text: string): boolean => text.startsWith('Go: ')

/**
 * The Go a Start card's call allows, from its `campaign_id` as the plugin sees the call's arguments, read as the cards'
 * server reads it: none, or only white space, is the proposal's create; an id of the runtime's shape is that agent's
 * start; anything else allows no Go (the server refuses it, and its card draws none).
 */
export function goOf(campaignId: unknown): string | null {
  if (campaignId === undefined || campaignId === null) return CREATE_GO
  if (typeof campaignId !== 'string') return null
  const id = campaignId.trim()
  if (id === '') return CREATE_GO
  const go = startGo(id)
  return isCardSentence(go) ? go : null
}

/** The tools whose fresh card shows its own first view: a view a whisper named before is forgotten when one runs. */
export const FRESH_CARD_TOOLS: readonly string[] = ['show_agent', 'show_agents'].map(name => `${CARDS_SERVER_PREFIX}${name}`)

/**
 * The whisper's switch, the bridge's half of it. The page's half is `WHISPER` in `ui/src/cards/agents-move.ts`, and a
 * test of the UI holds the two equal: one switch. Off, the bridge does nothing with a whisper: it is no sentence, so it
 * is left in the box like any other text, and no view is kept or told.
 */
export const WHISPER = true

/** How long the bridge stays armed after the last card's call, by the engine's clock; a send does not extend it. */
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
  /** When the last card's call armed the bridge; null while disarmed. A Stop keeps it: whispers are still taken out. */
  readonly armedAt: number | null
  /**
   * The id of that card's call (its `tool_use_id`); null while disarmed, and after a Stop, which ends sends until a
   * card's call arms the bridge anew.
   */
  readonly call: string | null
  /** The card's call whose one sentence was sent, or whose send was tried; null for none since the bridge was armed. */
  readonly spent: string | null
  /** The Go the last Start card's call allows, word for word; null for none since the bridge was armed. */
  readonly go: string | null
  /** The box's text as last accounted for; null before the bridge was first armed. */
  readonly seen: string | null
  /** When the last bridged send was made; 0 for none. */
  readonly sentAt: number
  /** How many changes to the box an event reported: a read during which one came acts on nothing. */
  readonly changes: number
  /**
   * A fresh sentence one read found, and the count of events when that read began: the next read sends it only where it
   * reads the same text and no event came between the two, and the session is idle. Null where the last read found none.
   * `waiting` says a read found the session not idle, and logged so once.
   */
  readonly pending: { readonly text: string; readonly changes: number; readonly waiting?: true } | null
}

export const disarmed: Bridge = {
  armedAt: null, call: null, spent: null, go: null, seen: null, sentAt: 0, changes: 0, pending: null,
}

/** Whether the bridge is armed at `now`: armed, not ten minutes ago or longer, and not by a later clock. */
export const isArmedAt = (bridge: Bridge, now: number): boolean =>
  bridge.armedAt !== null && now >= bridge.armedAt && now - bridge.armedAt < armedForMs

/** Whether the bridge may send: armed by a card's call, and no Stop since. */
export const sends = (bridge: Bridge): boolean => bridge.armedAt !== null && bridge.call !== null

/**
 * A card's tool was called at `now` by the call `call`, with the box reading `box`. Armed for ten minutes from now, with
 * one sentence to send for this call; where the bridge was not armed, what the box holds now is accounted for, so a
 * sentence already standing there is never sent: only a fill made while the bridge is armed is. A Start card's call
 * names `go`, the Go it allows or null for none; another card's call leaves it undefined, keeping the one allowed.
 */
export function armed(bridge: Bridge, now: number, box: string, call: string, go?: string | null): Bridge {
  // A bridge a Stop ended sends from is armed anew as a disarmed one is: what the box holds now is the person's.
  const from = isArmedAt(bridge, now) && bridge.call !== null ? bridge : { ...bridge, spent: null, go: null, seen: box, pending: null }
  return { ...from, armedAt: now, call, go: go === undefined ? from.go : go }
}

/**
 * The person pressed Stop: sends end at once, with nothing found kept for a later read and no Go allowed. The bridge
 * stays armed for the rest of its ten minutes only to take a whisper out of the box, which a press on the card may still
 * put there; a card's call arms its sends anew.
 */
export const stopped = (bridge: Bridge): Bridge => ({ ...bridge, call: null, spent: null, go: null, pending: null })

/** Ten minutes passed since the last card's call, or the session ended: disarmed, nothing kept for a later read. */
export const ended = (bridge: Bridge): Bridge => ({ ...stopped(bridge), armedAt: null })

/**
 * Who changed the box, as the engine stamps it: `edit` for a key the person typed or a paste (`prompt.edit`), else
 * the kind `prompt.change` carries.
 */
export type ChangeKind = 'edit' | 'history' | 'clear' | 'undo' | 'plugin' | 'app' | 'engine' | (string & {})

/**
 * The box changed by an act the engine reported. The text it left is accounted for and never sent, whatever the kind: a
 * key the person typed, an entry recalled from history, an undo, a clear, a draft the engine put back (a sentence the
 * bridge sent may come back that way after a Stop), another plugin's fill and the bridge's own, a remote surface's
 * composer changed by the app's hand (`app`), and a kind the engine adds later, which is read as `engine`. A card's
 * fill is sent only while no event reports it, so a fill the engine came to report would fall back to the person's
 * Enter.
 */
export const changedBy = (bridge: Bridge, _kind: ChangeKind, text: string): Bridge =>
  ({ ...bridge, seen: text, changes: bridge.changes + 1, pending: null })

/** The text a key or a paste leaves in the box, as the engine splices it: known before the edit settles. */
export const spliced = (edit: { readonly text: string; readonly start: number; readonly end: number; readonly inputText: string }): string =>
  edit.text.slice(0, edit.start) + edit.inputText + edit.text.slice(edit.end)

/**
 * How a whisper stood in the box: alone in it; appended to the draft the bridge last read; or alone where the bridge
 * last read a draft, which the page's fill replaced.
 */
export type WhisperHow = 'alone' | 'appended' | 'replaced'

/**
 * Why a fresh text the bridge found was not sent, where the log is told: a sentence appended to a draft (by the
 * separator between them), a Go no Start card's call allowed, a sentence of a card's call already spent, a sentence
 * found after a Stop, or one that waits in the box for the session to be idle.
 */
export type Note =
  | { readonly kind: 'appended'; readonly separator: string }
  | { readonly kind: 'go'; readonly sentence: string }
  | { readonly kind: 'spent'; readonly sentence: string }
  /** A sentence found after a Stop: never sent. */
  | { readonly kind: 'stopped'; readonly sentence: string }
  /** A sentence left in the box while the session is not idle, once: the first idle read sends it. */
  | { readonly kind: 'waiting'; readonly sentence: string }

/** What one read of the box comes to. */
export type Tick =
  /** The bridge is no longer armed: its timer is cancelled. */
  | { readonly act: 'disarm'; readonly bridge: Bridge }
  /** Nothing is sent; `note`, where there is one, says why a fresh text was not. */
  | { readonly act: 'none'; readonly bridge: Bridge; readonly note?: Note }
  /**
   * The box is emptied, then the sentence sent: the card's call is spent. `restore`, where there is one, is the draft the
   * fill replaced, put back after the send.
   */
  | { readonly act: 'send'; readonly bridge: Bridge; readonly sentence: string; readonly restore?: string }
  /** A whisper: the box is filled with `restore` (empty, or the draft as it was), nothing is sent, the view is kept. */
  | {
    readonly act: 'whisper'
    readonly bridge: Bridge
    readonly view: View
    readonly restore: string
    readonly how: WhisperHow
  }

/** A whisper in `box`, and what the box held before it, given the text the bridge last read; null where there is none. */
function whisperIn(box: string, last: string | null): { view: View; restore: string; how: WhisperHow } | null {
  const draft = last ?? ''
  const alone = whisperView(box)
  if (alone !== null) return draft === '' ? { view: alone, restore: '', how: 'alone' } : { view: alone, restore: draft, how: 'replaced' }
  if (draft === '' || !box.startsWith(draft)) return null
  const appended = whisperView(box.slice(draft.length).trimStart())
  return appended === null ? null : { view: appended, restore: draft, how: 'appended' }
}

/** Whether the bridge may send `text`: one of the cards' sentences, and where it is a Go, the one a Start card allowed. */
const sendable = (bridge: Bridge, text: string): boolean => isCardSentence(text) && (!isGo(text) || text === bridge.go)

/**
 * The draft a fill replaced: the box's text as last accounted for, by a read or by an event, where it was neither empty,
 * a sentence nor a whisper. Any event since would have accounted the box anew, so none came between it and the fill.
 */
const draftOf = (seen: string | null): string | null =>
  seen === null || seen === '' || isCardSentence(seen) || whisperView(seen) !== null ? null : seen

/** The longest separator between a draft and a sentence appended to it that is still read as one. */
const separatorMax = 4

/** A separator holds no letter and no digit: one that does is text, and the box is no draft with a sentence after it. */
const wordy = /[\p{L}\p{N}]/u

/**
 * Where `box` is the draft last accounted for, then a separator, then exactly one sentence, the separator; else null.
 * The host's fill appended the sentence to the person's draft: the box is left alone, and the separator is logged by
 * its character codes alone, so the separator the host uses is learnt without any text of the draft.
 */
function appendedTo(box: string, seen: string | null): string | null {
  if (seen === null || seen === '' || !box.startsWith(seen)) return null
  const tail = box.slice(seen.length)
  for (let cut = 0; cut <= Math.min(separatorMax, tail.length); cut++) {
    const separator = tail.slice(0, cut)
    if (wordy.test(separator)) return null
    if (isCardSentence(tail.slice(cut))) return separator
  }
  return null
}

/** Why a fresh `box` that is not sent was not, for the log; null where it is no sentence and not appended to a draft. */
function noteOf(bridge: Bridge, box: string): Note | null {
  if (!isCardSentence(box)) {
    const separator = appendedTo(box, bridge.seen)
    return separator === null ? null : { kind: 'appended', separator }
  }
  return isGo(box) && box !== bridge.go ? { kind: 'go', sentence: box } : { kind: 'spent', sentence: box }
}

/**
 * One read of the box at `now`: it read `box`, and `changes` events had been counted when the read began; `last` is the
 * box's text as the bridge read it before; `idle` says whether the session was idle when the read began. A sentence is
 * sent only where all of these hold: the bridge is armed; no event came during the read; the box differs from the text
 * last accounted for, so it is a fill nothing explained; no Stop came since the card's call that armed the bridge (a
 * sentence found after one is accounted for, and left in the box); it reads exactly one closed sentence, nothing before
 * or after it, and a Go only where the last Start card's call allowed that Go; that card's call has not had its
 * sentence (else the fill is accounted for, and left for the person's Enter); no bridged send was made in the last
 * second (inside it the fill waits for a later read, unaccounted); the read before this one found the same text, with no
 * event between the two, since the engine reports a change only after the box holds it; and the session is idle: while
 * the agent works, the sentence waits in the box, unaccounted and its card's call unspent, and the first idle read sends
 * it, so the engine holds a sentence of the bridge's behind a turn only where one begins between that read and the
 * send. Under the same first three, and only with the whisper switched on (`whispering`), a whisper alone in the box,
 * or appended to the draft last read, is never sent: the box is filled back with what it held before it, after a Stop
 * too, and whether the session is idle or not.
 */
export function tickAt(
  bridge: Bridge,
  now: number,
  box: string,
  changes: number,
  last: string | null = null,
  whispering: boolean = WHISPER,
  idle: boolean = true,
): Tick {
  if (!isArmedAt(bridge, now)) return { act: 'disarm', bridge: ended(bridge) }
  if (bridge.changes !== changes || box === bridge.seen) return { act: 'none', bridge: { ...bridge, pending: null } }
  const whisper = whispering ? whisperIn(box, last) : null
  if (whisper !== null) return { act: 'whisper', bridge: { ...bridge, seen: box, pending: null }, ...whisper }
  if (bridge.call === null) {
    const after = { ...bridge, seen: box, pending: null }
    return isCardSentence(box) ? { act: 'none', bridge: after, note: { kind: 'stopped', sentence: box } } : { act: 'none', bridge: after }
  }
  if (!sendable(bridge, box) || bridge.spent === bridge.call) {
    const note = noteOf(bridge, box)
    return { act: 'none', bridge: { ...bridge, seen: box, pending: null }, ...(note === null ? {} : { note }) }
  }
  if (bridge.sentAt > 0 && (now < bridge.sentAt || now - bridge.sentAt < sendGapMs)) return { act: 'none', bridge: { ...bridge, pending: null } }
  const held = bridge.pending
  if (held === null || held.text !== box || held.changes !== changes) return { act: 'none', bridge: { ...bridge, pending: { text: box, changes } } }
  if (!idle) {
    const after: Bridge = { ...bridge, pending: { ...held, waiting: true } }
    return held.waiting === true ? { act: 'none', bridge: after } : { act: 'none', bridge: after, note: { kind: 'waiting', sentence: box } }
  }
  const restore = draftOf(bridge.seen)
  return {
    act: 'send',
    bridge: { ...bridge, seen: box, sentAt: now, spent: bridge.call, pending: null },
    sentence: box,
    ...(restore === null ? {} : { restore }),
  }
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

/** Whether a card's tool answered: neither an error nor a hook's refusal. Only a card that answered arms the bridge. */
export const answered = (result: { readonly deny?: unknown; readonly isError?: unknown }): boolean =>
  result.deny === undefined && result.isError !== true

/** Whether a read may begin at `now`: none under way, or the one under way began past the limit or by a later clock. */
export const mayTickAt = (began: number, now: number): boolean => began === 0 || now < began || now - began >= tickLimitMs

/** Whether a send came back as entered: neither refused by the engine nor dropped on its way. */
export const wasSent = (result: { readonly drop?: string | undefined } | null): boolean =>
  result !== null && result.drop === undefined

/**
 * What the bridge keeps beside its rules of sending: the box's text as it last read it (by a read, an event, or its own
 * fill), the view the last whisper named, whether the person's prompt was told that view since it changed, and when the
 * last Agents card or Agent report was called (`cardAt`), by the engine's clock: a view is told only while that card is
 * fresh, within ten minutes of its call.
 */
export type Memory = {
  readonly read: string | null
  readonly view: View | null
  readonly told: boolean
  readonly cardAt: number | null
}

export const blank: Memory = { read: null, view: null, told: false, cardAt: null }

/** The box was read as `text`. */
export const readBox = (memory: Memory, text: string): Memory => ({ ...memory, read: text })

const sameView = (one: View | null, other: View): boolean =>
  one !== null && one.kind === other.kind && (one.kind === 'list' || (other.kind === 'agent' && one.id === other.id))

/** A whisper named `view`: the same view keeps whether it was told; another is kept, untold. */
export const viewed = (memory: Memory, view: View): Memory =>
  sameView(memory.view, view) ? memory : { ...memory, view, told: false }

/**
 * A fresh card shows its own first view, and a disarm, ten minutes on or the session's end, ends every view: the view is
 * forgotten, and the moment of the card's call with it.
 */
export const forgotten = (memory: Memory): Memory => ({ ...memory, view: null, told: false, cardAt: null })

/** An Agents card or an Agent report was called at `now` and armed the bridge: its view may be told for ten minutes. */
export const carded = (memory: Memory, now: number): Memory => ({ ...memory, cardAt: now })

/** The view was handed to a prompt that entered. */
export const told = (memory: Memory): Memory => ({ ...memory, told: true })

/**
 * The origins of a prompt the person sent: the Enter at the prompt, a Remote Control message, and the host's own turn
 * where the session is hosted (which is where the desktop app's prompt may come from). Never a plugin's, the bridge's own
 * sends included, a notification's, a schedule's or another session's.
 */
export const PERSON_ORIGINS: readonly string[] = ['composer', 'bridge', 'sdk']

/**
 * What the model reads beside a prompt of this origin sent at `now`: the view, once after it changed, in closed words,
 * and only within ten minutes of the last Agents card's or Agent report's call (with two such cards drawn, a view moved
 * on the older one is told until the newer call's ten minutes end); else null, and null where the clock could not be
 * read.
 */
export function contextFor(memory: Memory, origin: string, isMeta: boolean, now: number | null): string | null {
  if (memory.view === null || memory.told || isMeta || !PERSON_ORIGINS.includes(origin)) return null
  if (now === null || memory.cardAt === null || now < memory.cardAt || now - memory.cardAt >= armedForMs) return null
  return memory.view.kind === 'agent'
    ? `The Agents card in this conversation shows the Agent report of the agent ${memory.view.id}.`
    : 'The Agents card in this conversation shows the list of agents.'
}

/**
 * The prefix of every line the bridge writes to the debug log (`claude --debug` or `--debug-file`, where the engine leads
 * each line with the plugin's name), so what the bridge did is read from the log by this prefix alone.
 */
export const LOG_PREFIX = 'jason bridge:'

/** A sentence as a log line names it: its form's name, and the id it carries where it carries one; never the box. */
function named(sentence: string): string {
  const form = formOf(sentence)
  if (form === null) return 'a text of no form'
  return form.id === null ? form.name : `${form.name} ${form.id}`
}

/** A separator by its character codes alone, in decimal: never the text around it. */
const codesOf = (separator: string): string =>
  separator === '' ? 'none' : [...separator].map(character => String(character.codePointAt(0))).join(' ')

/** What happened to the draft a sent sentence had replaced. */
export type DraftOutcome = 'back' | 'not empty' | 'refused'

/** Why the bridge was disarmed. */
export type DisarmedBy = 'ten minutes' | 'end'

/** Every line the bridge logs, one fixed line per outcome: closed words, a sentence by its form's name and id. */
export const logLine = {
  armed: (tool: string): string => `${LOG_PREFIX} armed by ${tool.slice(CARDS_SERVER_PREFIX.length)}.`,
  sent: (sentence: string): string => `${LOG_PREFIX} sent ${named(sentence)}.`,
  notEntered: (sentence: string): string => `${LOG_PREFIX} the send of ${named(sentence)} did not enter.`,
  fillRefused: (sentence: string): string => `${LOG_PREFIX} the box refused to be emptied for ${named(sentence)}.`,
  givenBack: (sentence: string): string => `${LOG_PREFIX} put ${named(sentence)} back into the empty box.`,
  notGivenBack: (sentence: string): string => `${LOG_PREFIX} did not put ${named(sentence)} back: the box was not empty.`,
  draft: (outcome: DraftOutcome): string =>
    outcome === 'back'
      ? `${LOG_PREFIX} put back the draft a card sentence replaced.`
      : `${LOG_PREFIX} did not put back the draft a card sentence replaced: ${outcome === 'refused' ? 'the box refused it' : 'the box was not empty'}.`,
  appended: (separator: string): string =>
    `${LOG_PREFIX} saw a card sentence appended to a draft and did not send it; separator codes: ${codesOf(separator)}.`,
  goRefused: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: no Start card's call allowed it.`,
  spent: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: its card's call already had its sentence.`,
  event: (kind: string, sentence: string): string =>
    `${LOG_PREFIX} did not send ${named(sentence)}: an event changed the box (${kind}).`,
  told: (view: View): string =>
    `${LOG_PREFIX} added the card's view to the prompt's context: ${view.kind === 'agent' ? `agent ${view.id}` : 'list'}.`,
  afterStop: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: a Stop came after its card's call.`,
  waiting: (sentence: string): string => `${LOG_PREFIX} left ${named(sentence)} in the box until the session is idle.`,
  stopped: `${LOG_PREFIX} sends ended (stop); whispers are still taken out until the ten minutes are over.`,
  disarmed: (why: DisarmedBy): string => `${LOG_PREFIX} disarmed (${why}).`,
} as const

/** The line a note of a read is logged as. */
export function noteLine(note: Note): string {
  switch (note.kind) {
    case 'appended': return logLine.appended(note.separator)
    case 'go': return logLine.goRefused(note.sentence)
    case 'spent': return logLine.spent(note.sentence)
    case 'stopped': return logLine.afterStop(note.sentence)
    case 'waiting': return logLine.waiting(note.sentence)
  }
}

/** The plugin's own name, as the engine stamps a fill of its own: the bridge's own fills are no event to log. */
export const PLUGIN_NAME = 'jason'

/** The kinds of change the engine names today, as a line repeats them. */
const KNOWN_KINDS: readonly string[] = ['history', 'clear', 'undo', 'app', 'engine']

/**
 * The event that changed the box, as a log line names it: `edit` for a key or a paste, a kind the engine names, `other
 * plugin` for another plugin's fill, `unknown` for a kind not known yet; null for the bridge's own fill.
 */
export function eventKind(origin: { readonly kind: string; readonly name?: string }): string | null {
  if (origin.kind === 'edit') return 'edit'
  if (origin.kind === 'plugin') return origin.name === PLUGIN_NAME ? null : 'other plugin'
  return KNOWN_KINDS.includes(origin.kind) ? origin.kind : 'unknown'
}

/** What the bridge writes to the debug log of a whisper, one fixed line each, no text of the box in any. */
export const WHISPER_LINES: Readonly<Record<WhisperHow | 'refused', string>> = {
  alone: `${LOG_PREFIX} took a whisper out of the box (alone).`,
  appended: `${LOG_PREFIX} took a whisper off the end of a draft and put the draft back (appended).`,
  replaced: `${LOG_PREFIX} took out a whisper that replaced a draft and put the draft back (replaced).`,
  refused: `${LOG_PREFIX} the box kept a whisper it was asked to give up (refused).`,
}
