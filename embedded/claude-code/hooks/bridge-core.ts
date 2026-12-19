import { formOf, holdsPress, isCardSentence, pressOf, pressStampsIn, stampsIn, whisperView } from './sentences'
import type { Press, View } from './sentences'

// The composer bridge's rules, a plain core with no engine in it. A card's page has no way to send a message: its
// buttons put one of Jason's closed sentences into the message box, unsent. While a card was drawn lately in this
// session, the bridge reads the box on a timer, and where a change no act of the person's explains left it reading
// exactly one of those sentences with the press stamp the page puts after it, a stamp never seen before and made within
// a minute of the engine's clock when first read, empties it and sends that sentence, bare, as the person's own words:
// a sentence without a stamp is never sent, typed, pasted or recalled, nor one whose stamp was seen before; one for
// each card's call, only while the session is idle (while the agent works the sentence waits in the box, unsent), and
// none after the person's Stop. A Go is sent only after a Start card's call, and only the one that call allows. A press
// with the person's draft in the box is sent the same way, where the fill replaced the draft or put the stamped
// sentence into it, at its end or inside it, the draft around it exactly as the bridge last read it; the draft is put
// back after the send, letter for letter, with the caret where the press stood, and a send that does not go gives the
// box back as it stood, the stamp alone cut out; either goes back only into a box that stands empty, at once or at a
// later read, so a key typed in that moment costs the draft. A sentence without a stamp, in a draft or alone, two
// stamped sentences, and a draft that changed by one character are never sent. Everything else in the box is left
// alone. A whisper, the view the Agents card moved to on a press, is taken out of the box and never sent, alone or put
// into the draft, after a Stop too, until the ten minutes are over: the bridge keeps the view, and hands it to the
// model with the person's next prompt while the Agents card is fresh. Every outcome is one fixed line of the debug log,
// led by `jason bridge:`.

/** The prefix of every tool of the cards' server, as Claude Code names a plugin's server: plugin jason, server jason. */
export const CARDS_SERVER_PREFIX = 'mcp__plugin_jason_jason__'

/** The cards' tools, each by its full name: a call of any of them arms the bridge. */
export const CARD_TOOLS: readonly string[] = ['show_today', 'show_agent', 'show_agents', 'show_needs', 'show_start', 'show_plugins', 'show_plugin']
  .map(name => `${CARDS_SERVER_PREFIX}${name}`)

/** The Start card's tool: the one card whose call allows a Go. */
export const START_TOOL = `${CARDS_SERVER_PREFIX}show_start`

/** The Plugin card's tool: the one card whose call allows Install, where its answer draws it. */
export const PLUGIN_TOOL = `${CARDS_SERVER_PREFIX}show_plugin`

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

/** Whether a sentence is Install, the Plugin card's, by its form's name in the one table. */
const isInstall = (text: string): boolean => formOf(text)?.name === 'install-plugin'

/** A plain object, as JSON carries one; null for anything else. */
const objectOf = (value: unknown): Readonly<Record<string, unknown>> | null =>
  typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null

/**
 * Whether a Plugin card's answer draws Install, read from its result's `structuredContent` by the rule the card's page
 * draws it by (`pluginView` in `ui/src/cards/plugins-view.ts`, held equal to this one by a test of the UI): a ready plugin
 * of Jason's own, with the line that installs it, known not to be placed here. Anything else, a refusal, the runtime
 * unread or no answer the bridge can read, draws none.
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
 * How far a press stamp's moment may stand from the engine's clock, before or after, when a read first finds it: farther,
 * and the sentence is not sent. Judged once, so a wait for the session to be idle does not age it.
 */
export const stampWindowMs = 60_000

/** How many press stamps are kept, the newest: in the session, and in the tail kept for later sessions. */
export const STAMPS_KEPT = 200

/**
 * The key of the plugin's own store under which the tail of the presses' stamps seen is kept for later sessions: the
 * stamps that stood right after one of the cards' closed sentences, and no text.
 */
export const STAMP_STORE_KEY = 'bridge.stamps'

/**
 * How long a read of the box waits for the plugin's own store, at most, where it first finds a stamp never seen; and how
 * long the store has to answer a card's call's read before it counts as not answering. The store never gates a send.
 */
export const storeWaitMs = 1_000

/** How many times a write of the stamps is made, where another session wrote between its read and its write. */
export const STORE_TRIES = 3

/**
 * How long the view's following of a message the bridge sent waits, at most, for that message's row to be drawn: in
 * Claude Code's desktop app on Windows the row came about 1.2 seconds after the read that sent it, and the agents strip
 * waits two seconds after its own press; five leave room on a slower machine. Nothing else waits on it: the reads, the
 * sends and the draft owed go on at once.
 */
export const rowWaitMs = 5_000

/** A stamp as the store keeps it: its eight characters. */
const stampShape = /^[0-9a-z]{8}$/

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
  /**
   * Whether the last Plugin card's call drew Install, which allows its sentence; false for none since the bridge was
   * armed. The sentence names no plugin, so a press on an older card reads as a press on the last: where the last drew no
   * Install, none is sent.
   */
  readonly install: boolean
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
  /**
   * Every stamp seen, the newest last: in a read of the box, in a text an event left, in a prompt that entered, and in
   * the tail other sessions kept. A stamp is read wherever a space, a tilde and eight small letters or digits stand, so a
   * token of that shape in the person's text is among them. A stamp seen is never sent again, but the one in `fresh`.
   */
  readonly stamps: readonly string[]
  /**
   * The stamps among them that stood right after one of the cards' closed sentences, a press's, the newest last: the only
   * ones the plugin's own store keeps for later sessions, and never sent again however many other stamps come after them.
   */
  readonly presses: readonly string[]
  /**
   * The stamp a read first found within the window of the engine's clock, while the box still holds it and no event came
   * since: the one stamp whose sentence may be sent. Null for none.
   */
  readonly fresh: string | null
}

export const disarmed: Bridge = {
  armedAt: null, call: null, spent: null, go: null, install: false, seen: null, sentAt: 0, changes: 0, pending: null, stamps: [], presses: [],
  fresh: null,
}

/** The stamps with `more` joined to them, each once, the newest last, at most `STAMPS_KEPT`. */
function joined(stamps: readonly string[], more: readonly string[]): readonly string[] {
  const all = [...stamps, ...more]
  const once = all.filter((stamp, at) => all.indexOf(stamp) === at)
  return once.slice(-STAMPS_KEPT)
}

/** The stamps a stored value holds, read by their shape: anything else in it is dropped. */
const storedStamps = (stored: unknown): readonly string[] =>
  Array.isArray(stored) ? stored.filter((each): each is string => typeof each === 'string' && stampShape.test(each)) : []

/** The stamps other sessions kept, joined to those seen here before them: a stamp of a later session is never sent. */
export const recalled = (bridge: Bridge, stored: unknown): Bridge =>
  ({ ...bridge, stamps: joined(storedStamps(stored), bridge.stamps) })

/** The tail to keep for later sessions: what the store held, and the presses' stamps seen here, at most `STAMPS_KEPT`. */
export const tailOf = (stored: unknown, stamps: readonly string[]): string[] => [...joined(storedStamps(stored), stamps)]

/**
 * `text` stood somewhere a sentence must not be sent from: an event left it in the box, the box held it when the bridge
 * was armed, a read accounted for it unsent, or a prompt entered with it. Every stamp it holds, wherever it stands in it,
 * is spent, the fresh one with it, so a press the bridge had in front of it is never sent later, however the text around
 * it changes; those right after a closed sentence are a press's, and kept apart. A text with no stamp leaves the bridge as
 * it was.
 */
export function seenIn(bridge: Bridge, text: string): Bridge {
  const found = stampsIn(text)
  if (found.length === 0) return bridge
  const fresh = bridge.fresh !== null && found.includes(bridge.fresh) ? null : bridge.fresh
  return { ...bridge, stamps: joined(bridge.stamps, found), presses: joined(bridge.presses, pressStampsIn(text)), fresh }
}

/** Whether a stamp was seen before: among every stamp seen, or among the presses' alone. */
export const stampSeen = (bridge: Bridge, stamp: string): boolean => bridge.stamps.includes(stamp) || bridge.presses.includes(stamp)

/**
 * A read at `now` found a stamped sentence. Its stamp is the fresh one: it may still be sent. Seen before: never. Never
 * seen: kept as seen, and fresh only where its moment stands within the window of `now`.
 */
function sighted(bridge: Bridge, press: Press, now: number): { readonly bridge: Bridge; readonly verdict: 'fresh' | 'seen' | 'late' } {
  if (bridge.fresh === press.stamp) return { bridge, verdict: 'fresh' }
  if (stampSeen(bridge, press.stamp)) return { bridge, verdict: 'seen' }
  const seen: Bridge = { ...bridge, stamps: joined(bridge.stamps, [press.stamp]), presses: joined(bridge.presses, [press.stamp]) }
  return Math.abs(press.at - now) <= stampWindowMs
    ? { bridge: { ...seen, fresh: press.stamp }, verdict: 'fresh' }
    : { bridge: seen, verdict: 'late' }
}

/** Whether the bridge is armed at `now`: armed, not ten minutes ago or longer, and not by a later clock. */
export const isArmedAt = (bridge: Bridge, now: number): boolean =>
  bridge.armedAt !== null && now >= bridge.armedAt && now - bridge.armedAt < armedForMs

/**
 * Whether a read at `now` disarms the bridge, which needs no box: it is not armed, or was armed ten minutes ago or
 * longer; never a read whose moment stands before an arming that landed while it read.
 */
export const disarmsAt = (bridge: Bridge, now: number): boolean =>
  !(bridge.armedAt !== null && now < bridge.armedAt) && !isArmedAt(bridge, now)

/** Whether the bridge may send: armed by a card's call, and no Stop since. */
export const sends = (bridge: Bridge): boolean => bridge.armedAt !== null && bridge.call !== null

/**
 * A card's tool was called at `now` by the call `call`, with the box reading `box`. Armed for ten minutes from now, with
 * one sentence to send for this call; where the bridge was not armed, or the call is a Start card's, what the box holds
 * now is accounted for, so a sentence already standing there is never sent: only a fill made after the call is. A Start
 * card's call names `go`, the Go it allows or null for none; another card's call leaves it undefined, keeping the one
 * allowed. A Plugin card's call names `install`, whether its answer drew Install, and accounts the box anew as a Start
 * card's does; another card's call leaves it undefined, keeping what the last Plugin card allowed.
 */
export function armed(bridge: Bridge, now: number, box: string, call: string, go?: string | null, install?: boolean): Bridge {
  // A bridge a Stop ended sends from is armed anew as a disarmed one is: what the box holds now is the person's, and the
  // stamp of every press standing there, alone or in a draft, is spent.
  // A Start card's call accounts the box anew too, so a Go pressed before it and still waiting there is never sent by the
  // Go this call allows: only a press made after it is. So does a Plugin card's call, so an Install pressed on an earlier
  // card and still waiting there is never sent as the yes to this one.
  const from = isArmedAt(bridge, now) && bridge.call !== null && go === undefined && install === undefined
    ? bridge
    : seenIn({ ...bridge, spent: null, go: null, install: false, seen: box, pending: null, fresh: null }, box)
  // A card's call that accounts the box anew keeps what the other kind of card allowed while armed: a Go stays a Go
  // across a Plugin card, and Install across a Start card.
  const kept = isArmedAt(bridge, now) && bridge.call !== null ? bridge : from
  return {
    ...from,
    armedAt: now,
    call,
    go: go === undefined ? kept.go : go,
    install: install === undefined ? kept.install : install,
  }
}

/**
 * The person pressed Stop: sends end at once, with nothing found kept for a later read and no Go allowed. The bridge
 * stays armed for the rest of its ten minutes only to take a whisper out of the box, which a press on the card may still
 * put there; a card's call arms its sends anew.
 */
export const stopped = (bridge: Bridge): Bridge =>
  ({ ...bridge, call: null, spent: null, go: null, install: false, pending: null, fresh: null })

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
 * composer changed by the app's hand (`app`), and a kind the engine adds later, which is read as `engine`; every stamp
 * it holds is spent. A card's fill is sent only while no event reports it, so a fill the engine came to report would
 * fall back to the person's Enter.
 */
export const changedBy = (bridge: Bridge, _kind: ChangeKind, text: string): Bridge =>
  ({ ...seenIn(bridge, text), seen: text, changes: bridge.changes + 1, pending: null, fresh: null })

/** The text a key or a paste leaves in the box, as the engine splices it: known before the edit settles. */
export const spliced = (edit: { readonly text: string; readonly start: number; readonly end: number; readonly inputText: string }): string =>
  edit.text.slice(0, edit.start) + edit.inputText + edit.text.slice(edit.end)

/**
 * How a whisper stood in the box: alone in it; appended to the draft the bridge last read; alone where the bridge last
 * read a draft, which the page's fill replaced; or put inside that draft, the draft around it exactly as it stood.
 */
export type WhisperHow = 'alone' | 'appended' | 'replaced' | 'inserted'

/**
 * Why a fresh text the bridge found was not sent, where the log is told: a sentence appended to a text it may not be put
 * into (by the separator between them), a sentence with no press stamp, one whose stamp was seen before or stands more
 * than the window from the engine's clock, a Go no Start card's call allowed, a sentence of a card's call already spent,
 * a sentence found after a Stop, a press the box changed around before it was sent, or one that waits in the box for the
 * session to be idle.
 */
export type Note =
  /**
   * A sentence after a text, a separator between them: a bare sentence after a draft, or a press after a text it may not
   * be put into (a draft that holds a press of its own, a sentence, a text the box can be read as in two ways).
   */
  | { readonly kind: 'appended'; readonly separator: string }
  /** A closed sentence with no press stamp: typed, pasted, recalled, or put there by anything but a press. */
  | { readonly kind: 'bare'; readonly sentence: string }
  /** A stamped sentence whose stamp was seen before. */
  | { readonly kind: 'seen'; readonly sentence: string }
  /** A stamped sentence whose stamp stood more than the window from the engine's clock when first read. */
  | { readonly kind: 'late'; readonly sentence: string }
  | { readonly kind: 'go'; readonly sentence: string }
  /** Install where the last Plugin card drawn showed none, or no Plugin card was drawn since the bridge was armed. */
  | { readonly kind: 'install'; readonly sentence: string }
  | { readonly kind: 'spent'; readonly sentence: string }
  /** A sentence found after a Stop: never sent. */
  | { readonly kind: 'stopped'; readonly sentence: string }
  /** A sentence left in the box while the session is not idle, once: the first idle read sends it. */
  | { readonly kind: 'waiting'; readonly sentence: string }
  /** A whisper that landed over a sentence: the sentence is put back as it stood, and never sent. */
  | { readonly kind: 'whispered'; readonly sentence: string }
  /** A sentence with a mark after it that is no press stamp: a stamp the host changed, say. */
  | { readonly kind: 'marked'; readonly sentence: string }
  /**
   * A press in a box that changed with no event since a read found a press in it: the draft deleted around it, its stamp
   * changed by hand, or a second press over it, say. The page never moves what it put in the box, so the change is the
   * person's, and the press is theirs to send.
   */
  | { readonly kind: 'moved'; readonly sentence: string }

/** What one read of the box comes to. */
export type Tick =
  /** The bridge is no longer armed: its timer is cancelled. */
  | { readonly act: 'disarm'; readonly bridge: Bridge }
  /** Nothing is sent; `note`, where there is one, says why a fresh text was not. */
  | { readonly act: 'none'; readonly bridge: Bridge; readonly note?: Note }
  /**
   * The box is emptied, then the sentence sent: the card's call is spent. `restore`, where there is one, is the draft the
   * fill replaced or was put into, put back after the send. `into` says the press was put into the draft; there alone,
   * `at` is the offset in the box at which its sentence began, where the caret goes back, and `back` is what the
   * emptied box is given back should the sentence not be sent: the box as it stood, its stamp cut out. Elsewhere the
   * sentence is given back.
   */
  | {
    readonly act: 'send'
    readonly bridge: Bridge
    readonly sentence: string
    readonly restore?: string
    readonly into?: true
    readonly at?: number
    readonly back?: string
  }
  /**
   * A whisper: the box is filled with `restore` (empty, or the draft as it was), nothing is sent, the view is kept.
   * `note`, where there is one, says the draft was a sentence, put back and not sent.
   */
  | {
    readonly act: 'whisper'
    readonly bridge: Bridge
    readonly view: View
    readonly restore: string
    readonly how: WhisperHow
    readonly note?: Note
  }

/**
 * A whisper in `box`, and what the box held before it, given the text the bridge last read; null where there is none.
 * What goes back is always that text exactly, never the box with something cut out of it.
 */
function whisperIn(box: string, last: string | null): { view: View; restore: string; how: WhisperHow } | null {
  const draft = last ?? ''
  const alone = whisperView(box)
  if (alone !== null) return draft === '' ? { view: alone, restore: '', how: 'alone' } : { view: alone, restore: draft, how: 'replaced' }
  if (draft === '') return null
  const appended = box.startsWith(draft) ? whisperView(box.slice(draft.length).trimStart()) : null
  if (appended !== null) return { view: appended, restore: draft, how: 'appended' }
  const inside = whisperInside(box, draft)
  return inside === null ? null : { view: inside, restore: draft, how: 'inserted' }
}

/**
 * The view of the whisper put inside `draft`, where `box` is the draft with one whisper put into it and the draft around
 * it exactly as it stood, nothing between them; where the draft holds the whisper's words the box may read so at more
 * than one place, and every place must read the same whisper. Null for anything else.
 */
function whisperInside(box: string, draft: string): View | null {
  const size = box.length - draft.length
  const read = new Set(placesInside(box, draft).map(at => box.slice(at, at + size)).filter(text => whisperView(text) !== null))
  const [only] = read
  return read.size === 1 && only !== undefined ? whisperView(only) : null
}

/**
 * Whether the bridge may send `text`: one of the cards' sentences; where it is a Go, the one a Start card allowed; where it
 * is Install, only while the last Plugin card drawn showed it.
 */
const sendable = (bridge: Bridge, text: string): boolean =>
  isCardSentence(text) && (!isGo(text) || text === bridge.go) && (!isInstall(text) || bridge.install)

/**
 * The draft a fill replaced or was put into: the box's text as last accounted for, by a read or by an event, where it was
 * neither empty, a sentence nor a whisper. Any event since would have accounted the box anew, so none came between it and
 * the fill.
 */
const draftOf = (seen: string | null): string | null =>
  seen === null || seen === '' || isCardSentence(seen) || pressOf(seen) !== null || whisperView(seen) !== null ? null : seen

/** The longest separator between a draft and a sentence appended to it that is still read as one. */
const separatorMax = 4

/** A separator holds no letter and no digit: one that does is text, and the box is no draft with a sentence after it. */
const wordy = /[\p{L}\p{N}]/u

/**
 * Every offset at which `box` reads as `draft` with a text of `box.length - draft.length` characters put inside it, the
 * draft before and after that text exactly as it stands: from the draft's start up to its last character, never its end.
 */
function placesInside(box: string, draft: string): readonly number[] {
  if (box.length <= draft.length) return []
  let before = 0
  while (before < draft.length && box[before] === draft[before]) before++
  let after = 0
  while (after < draft.length && box[box.length - 1 - after] === draft[draft.length - 1 - after]) after++
  const places: number[] = []
  for (let at = draft.length - after; at <= Math.min(before, draft.length - 1); at++) places.push(at)
  return places
}

/** A press put into the person's draft, and the offset in the box at which its sentence begins. */
type Inserted = { readonly press: Press; readonly at: number }

/**
 * The press put into the person's draft: where `box` is the draft last accounted for (`seen`, as `draftOf` reads it,
 * holding no press of its own, `holdsPress`) with exactly one stamped closed sentence put into it, and nothing else
 * changed. At the draft's end a separator `appendedTo` allows may stand between them; inside the draft nothing may, and
 * the box with the press cut out is the draft exactly. Null where the box reads so at no place, or at more than one; a
 * draft with no press of its own never reads so at two, since each reading's press would end in a stamp the draft
 * holds, with the sentence before it.
 */
function insertedIn(box: string, seen: string | null): Inserted | null {
  const draft = draftOf(seen)
  if (draft === null || holdsPress(draft) || box.length <= draft.length) return null
  const found: Inserted[] = []
  if (box.startsWith(draft)) {
    const tail = box.slice(draft.length)
    for (let cut = 0; cut <= Math.min(separatorMax, tail.length); cut++) {
      if (wordy.test(tail.slice(0, cut))) break
      const press = pressOf(tail.slice(cut))
      if (press !== null) found.push({ press, at: draft.length + cut })
    }
  }
  const size = box.length - draft.length
  for (const at of placesInside(box, draft)) {
    const press = pressOf(box.slice(at, at + size))
    if (press !== null) found.push({ press, at })
  }
  return found.length === 1 ? (found[0] ?? null) : null
}

/**
 * The box a press was put into, with the press's stamp cut out of it and nothing else: the draft with the sentence where
 * it stood, which is what the box is given back should the sentence not be sent.
 */
const unstamped = (box: string, { press, at }: Inserted): string => {
  const stampAt = at + press.sentence.length
  return box.slice(0, stampAt) + box.slice(stampAt + ' ~'.length + press.stamp.length)
}

/**
 * The press a read of `box` judges, given the text last accounted for: the box exactly one closed sentence and its stamp,
 * or the person's draft with exactly one such press put into it (`insertedIn`); null for anything else.
 */
export const pressIn = (box: string, seen: string | null): Press | null => pressOf(box) ?? insertedIn(box, seen)?.press ?? null

/**
 * Where `box` is the text last accounted for, then a separator, then exactly one sentence, stamped or not, that is not
 * sent from there (a bare sentence after a draft, or a press after a text it may not be put into): the separator, and the
 * sentence as it stands after it; else null. The box is left alone, and the separator is logged by its character codes
 * alone, so the separator the host uses is learnt without any text of the draft.
 */
function appendedTo(box: string, seen: string | null): { readonly separator: string; readonly rest: string } | null {
  if (seen === null || seen === '' || !box.startsWith(seen)) return null
  const tail = box.slice(seen.length)
  for (let cut = 0; cut <= Math.min(separatorMax, tail.length); cut++) {
    const separator = tail.slice(0, cut)
    if (wordy.test(separator)) return null
    const rest = tail.slice(cut)
    if (isCardSentence(rest) || pressOf(rest) !== null) return { separator, rest }
  }
  return null
}

/** The longest mark after a sentence read as one: a stamp is ten characters with its space and tilde. */
const markMax = 24

/**
 * Where `box` is one of the cards' closed sentences with one mark after it, white space around it allowed, that is no
 * stamp (a tilde the host escaped, a stamp cut short or changed), the sentence; else null. A mark is one run of
 * characters with no white space in it, holding a tilde or a digit: a word after a sentence is the person's text.
 */
function markedOf(box: string): string | null {
  for (let cut = 1; cut < box.length; cut++) {
    const sentence = box.slice(0, cut)
    if (!isCardSentence(sentence)) continue
    const mark = box.slice(cut).trim()
    if (mark !== '' && mark.length <= markMax && /^\S+$/.test(mark) && /[~\d]/.test(mark)) return sentence
  }
  return null
}

/**
 * Why a stamped `sentence` that is not sent was not, for the log: a Go no Start card allowed, Install the last Plugin card
 * did not draw, or a call already spent.
 */
const refusedFor = (bridge: Bridge, sentence: string): Note =>
  isGo(sentence) && sentence !== bridge.go
    ? { kind: 'go', sentence }
    : isInstall(sentence) && !bridge.install
      ? { kind: 'install', sentence }
      : { kind: 'spent', sentence }

/**
 * One read of the box at `now`: it read `box`, and `changes` events had been counted when the read began; `last` is the
 * box's text as the bridge read it before; `idle` says whether the session was idle when the read began. A sentence is
 * sent only where all of these hold: the bridge is armed; no event came during the read; the box differs from the text
 * last accounted for, so it is a fill nothing explained; it reads exactly one closed sentence and its press stamp,
 * nothing before, after or between, or it is the person's draft last accounted for with exactly one such press put into
 * it (at the draft's end, a separator of at most four characters with no letter or digit allowed between them; inside
 * it, the draft around the press exactly as it stood; a draft that holds a press of its own takes none); a bare
 * sentence, alone or with a draft, and any other text are accounted for, every stamp in them spent, and left in the box;
 * the stamp is the one a read first found within the window of the engine's clock, and no event came since (a stamp seen
 * before, or one outside the window, is accounted for and left in the box); no Stop came since the card's call that
 * armed the bridge; a Go only where the last Start card's call allowed that Go; Install only where the last Plugin
 * card's call drew it; that card's call has not had its sentence (a stamped sentence the bridge will not send spends its stamp, and is left for the person's Enter); no
 * bridged send was made in the last second (inside it the fill waits for a later read, unaccounted); the read before
 * this one found the same text, with no event between the two, since the engine reports a change only after the box
 * holds it (a box that changed in any way since a read found a press in it, with no event, its stamp's own characters
 * included, is the person's edit: accounted for and left; so is a second press over a waiting one where the host's fill
 * replaces the box); and the session is idle: while the agent works, the sentence waits in the box, unaccounted, its
 * stamp fresh and its card's call unspent, and the first idle read sends it, so the engine holds a sentence of the
 * bridge's behind a turn only where one begins between that read and the send. What is sent is the sentence without its
 * stamp, and a draft it replaced or was put into is named to put back. Under the same first three, and only with the
 * whisper switched on (`whispering`), a whisper alone in the box, or appended to or put inside the draft last read, is
 * never sent: the box is filled back with what it held before it, after a Stop too, the session idle or not.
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
  // A read whose moment stands before the arming that landed while it read acts on nothing, and never disarms the bridge
  // just armed: the next read decides.
  if (bridge.armedAt !== null && now < bridge.armedAt) return { act: 'none', bridge }
  if (disarmsAt(bridge, now)) return { act: 'disarm', bridge: ended(bridge) }
  // A box back at the text last accounted for no longer holds what a read found: nothing found is kept, the fresh stamp
  // included, so the same press put back later (an undo, a paste, a draft the host restores) is a stamp seen before.
  if (bridge.changes !== changes || box === bridge.seen) return { act: 'none', bridge: { ...bridge, pending: null, fresh: null } }
  const whisper = whispering ? whisperIn(box, last) : null
  if (whisper !== null) {
    // A whisper that landed over a sentence, one waiting for the session to be idle say, alone or in the person's draft:
    // the sentence is put back as it stood, and is the person's to send; its stamp is spent, and the log says so.
    const waited = pressIn(whisper.restore, bridge.seen)?.sentence ?? (isCardSentence(whisper.restore) ? whisper.restore : null)
    const after: Bridge = { ...seenIn(bridge, whisper.restore), seen: box, pending: null, fresh: null }
    return { act: 'whisper', bridge: after, ...whisper, ...(waited === null ? {} : { note: { kind: 'whispered', sentence: waited } }) }
  }
  const alone = pressOf(box)
  const inserted = alone === null ? insertedIn(box, bridge.seen) : null
  const press = alone ?? inserted?.press ?? null
  if (press === null) {
    // No press: left in the box, accounted for, and every stamp it holds spent, so a press in it is never sent later,
    // whatever the text around it becomes. A bare sentence is noted, and so is a sentence after a text it may not be put
    // into, and a sentence with a mark after it that is no stamp, a stamp the host changed, say.
    const appended = isCardSentence(box) ? null : appendedTo(box, bridge.seen)
    const after: Bridge = seenIn({ ...bridge, seen: box, pending: null, fresh: null }, box)
    const marked = isCardSentence(box) || appended !== null ? null : markedOf(box)
    const note: Note | null = isCardSentence(box)
      ? { kind: 'bare', sentence: box }
      : appended !== null
        ? bridge.call === null ? null : { kind: 'appended', separator: appended.separator }
        : marked === null ? null : { kind: 'marked', sentence: marked }
    return { act: 'none', bridge: after, ...(note === null ? {} : { note }) }
  }
  // A press in a box that changed with no event since a read found a press in it (the draft deleted around it or put
  // back before it, the stamp's own characters changed, a second press over it where the host's fill replaces the box):
  // the page never moves what it put in the box, and the desktop app reports no event for a key, so the change is the
  // person's, and the press is theirs to send. It is accounted for, every stamp in it spent, and the log says so.
  if (bridge.pending !== null && bridge.pending.text !== box) {
    const after: Bridge = seenIn({ ...bridge, seen: box, pending: null, fresh: null }, box)
    return { act: 'none', bridge: after, note: { kind: 'moved', sentence: press.sentence } }
  }
  const { bridge: judged, verdict } = sighted(bridge, press, now)
  const sentence = press.sentence
  /** Not sent: the box is accounted for and left alone, its stamp spent, and the log told why. */
  const leftWith = (note: Note): Tick => ({ act: 'none', bridge: { ...judged, seen: box, pending: null, fresh: null }, note })
  if (verdict !== 'fresh') return leftWith({ kind: verdict, sentence })
  if (judged.call === null) return leftWith({ kind: 'stopped', sentence })
  if (!sendable(judged, sentence) || judged.spent === judged.call) return leftWith(refusedFor(judged, sentence))
  if (judged.sentAt > 0 && (now < judged.sentAt || now - judged.sentAt < sendGapMs)) return { act: 'none', bridge: { ...judged, pending: null } }
  const held = judged.pending
  if (held === null || held.text !== box || held.changes !== changes) return { act: 'none', bridge: { ...judged, pending: { text: box, changes } } }
  if (!idle) {
    const after: Bridge = { ...judged, pending: { ...held, waiting: true } }
    return held.waiting === true ? { act: 'none', bridge: after } : { act: 'none', bridge: after, note: { kind: 'waiting', sentence } }
  }
  // The draft is the text last accounted for: the one the fill replaced, or the one the press was put into, exactly.
  const restore = draftOf(judged.seen)
  return {
    act: 'send',
    bridge: { ...judged, seen: box, sentAt: now, spent: judged.call, pending: null, fresh: null },
    sentence,
    ...(restore === null ? {} : { restore }),
    ...(inserted === null ? {} : { into: true as const, at: inserted.at, back: unstamped(box, inserted) }),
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

/**
 * What the bridge owes the box it emptied, once the send came back, put back only into a box that stands empty: the
 * draft a sent sentence's fill replaced or was put into (`into`); or, where the send did not go, the sentence, in the
 * draft it was put into, where it stood, and alone where it took the draft's place or there was none. `text` is what
 * the box is filled with, and `cursor`, where the press was put into the draft, where the caret goes: where the press
 * stood, in the draft at its place and after the sentence given back; elsewhere the box's own, at the end. The log
 * names the sentence alone, never the draft.
 */
export type Owed =
  | { readonly kind: 'draft'; readonly text: string; readonly into: boolean; readonly cursor?: number }
  | {
    readonly kind: 'sentence'
    readonly sentence: string
    readonly text: string
    readonly into: boolean
    readonly cursor?: number
  }

/** What a send leaves the box owed once it came back, `entered` or not: nothing where no draft was there. */
export function owedAfter(step: Extract<Tick, { act: 'send' }>, entered: boolean): Owed | null {
  const into = step.into === true
  const at = step.at
  if (entered) {
    if (step.restore === undefined) return null
    return { kind: 'draft', text: step.restore, into, ...(at === undefined ? {} : { cursor: Math.min(at, step.restore.length) }) }
  }
  const text = step.back ?? step.sentence
  return { kind: 'sentence', sentence: step.sentence, text, into, ...(at === undefined ? {} : { cursor: at + step.sentence.length }) }
}

/** The line that says what became of what was owed: put back, or why it was not. */
export const owedLine = (owed: Owed, outcome: DraftOutcome): string =>
  owed.kind === 'draft'
    ? logLine.draft(outcome, owed.into)
    : outcome === 'back'
      ? logLine.givenBack(owed.sentence, owed.into)
      : logLine.notGivenBack(owed.sentence, outcome)

/** A plain object, as JSON carries one; null for anything else. */
const bagOf = (value: unknown): Readonly<Record<string, unknown>> | null =>
  typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null

/**
 * The moment a card's facts were read, as its own `as_of` says in the result's `structuredContent`, which the card's page
 * counts its ten minutes from; null where the result names none the bridge can read.
 */
export function asOfIn(result: unknown): number | null {
  const asOf = bagOf(bagOf(result)?.['structuredContent'])?.['as_of']
  if (typeof asOf !== 'string') return null
  const at = Date.parse(asOf)
  return Number.isNaN(at) ? null : at
}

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

/** Whether a prompt of this origin is one the person sent: never one the host itself adds (`isMeta`). */
export const isPersonsPrompt = (origin: string, isMeta: boolean): boolean => !isMeta && PERSON_ORIGINS.includes(origin)

/**
 * What the model reads beside a prompt of this origin sent at `now`: the view, once after it changed, in closed words,
 * and only within ten minutes of the last Agents card's or Agent report's call (with two such cards drawn, a view moved
 * on the older one is told until the newer call's ten minutes end); else null, and null where the clock could not be
 * read.
 */
export function contextFor(memory: Memory, origin: string, isMeta: boolean, now: number | null): string | null {
  if (memory.view === null || memory.told || !isPersonsPrompt(origin, isMeta)) return null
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

/**
 * Why what the bridge owed the box was dropped unpaid: the box held something else, a prompt of the person's entered
 * first, the bridge was disarmed, or the box was owed another after it, by a later send that came back first.
 */
export type Unpaid = 'not empty' | 'prompt' | 'disarmed' | 'another'

/** Each reason a debt was dropped, as a log line says it. */
const unpaidWords: Readonly<Record<Unpaid, string>> = {
  'not empty': 'the box was not empty',
  prompt: 'a prompt of the person\'s entered first',
  disarmed: 'the bridge was disarmed',
  another: 'the box was owed another after it',
}

/** What happened to the draft a sent sentence had replaced, or was put into. */
export type DraftOutcome = 'back' | Unpaid

/** Why the bridge was disarmed. */
export type DisarmedBy = 'ten minutes' | 'end'

/** Every line the bridge logs, one fixed line per outcome: closed words, a sentence by its form's name and id. */
export const logLine = {
  armed: (tool: string): string => `${LOG_PREFIX} armed by ${tool.slice(CARDS_SERVER_PREFIX.length)}.`,
  sent: (sentence: string): string => `${LOG_PREFIX} sent ${named(sentence)}.`,
  notEntered: (sentence: string): string => `${LOG_PREFIX} the send of ${named(sentence)} did not enter.`,
  fillRefused: (sentence: string): string => `${LOG_PREFIX} the box refused to be emptied for ${named(sentence)}.`,
  /** A sentence not sent, put back into the box the bridge emptied: alone, or, `into`, in the draft it was put into. */
  givenBack: (sentence: string, into: boolean = false): string =>
    `${LOG_PREFIX} put ${named(sentence)} back into the empty box${into ? ', in the draft it was put into' : ''}.`,
  notGivenBack: (sentence: string, why: Unpaid = 'not empty'): string =>
    `${LOG_PREFIX} did not put ${named(sentence)} back: ${unpaidWords[why]}.`,
  /** The draft a sent sentence replaced, or, `into`, was put into. */
  draft: (outcome: DraftOutcome, into: boolean = false): string => {
    const draft = into ? 'the draft a card sentence was put into' : 'the draft a card sentence replaced'
    return outcome === 'back' ? `${LOG_PREFIX} put back ${draft}.` : `${LOG_PREFIX} did not put back ${draft}: ${unpaidWords[outcome]}.`
  },
  /** The box took what was put back, and its answer reads otherwise: a code point the box does not take, say. */
  otherwise: `${LOG_PREFIX} the box holds what was put back otherwise than it was given.`,
  appended: (separator: string): string =>
    `${LOG_PREFIX} saw a card sentence appended to a draft and did not send it; separator codes: ${codesOf(separator)}.`,
  goRefused: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: no Start card's call allowed it.`,
  installRefused: (sentence: string): string =>
    `${LOG_PREFIX} did not send ${named(sentence)}: the last Plugin card drawn showed no Install.`,
  spent: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: its card's call already had its sentence.`,
  event: (kind: string, sentence: string): string =>
    `${LOG_PREFIX} did not send ${named(sentence)}: an event changed the box (${kind}).`,
  told: (view: View): string =>
    `${LOG_PREFIX} added the card's view to the prompt's context: ${view.kind === 'agent' ? `agent ${view.id}` : 'list'}.`,
  afterStop: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: a Stop came after its card's call.`,
  bare: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: it carries no press stamp.`,
  seen: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: its press stamp was seen before.`,
  late: (sentence: string): string =>
    `${LOG_PREFIX} did not send ${named(sentence)}: its press stamp is more than a minute from this clock.`,
  marked: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: a mark after it is no press stamp.`,
  moved: (sentence: string): string => `${LOG_PREFIX} did not send ${named(sentence)}: the box changed around it before it was sent.`,
  unstamped: (sentence: string): string => `${LOG_PREFIX} took the press stamp off ${named(sentence)} as it entered.`,
  storeDown: `${LOG_PREFIX} the plugin's own store did not answer; the press stamps seen are kept by this session alone.`,
  waiting: (sentence: string): string => `${LOG_PREFIX} left ${named(sentence)} in the box until the session is idle.`,
  whispered: (sentence: string): string =>
    `${LOG_PREFIX} a whisper came while ${named(sentence)} waited; it is back in the box, unsent, for the person's Enter.`,
  stopped: `${LOG_PREFIX} sends ended (stop); whispers are still taken out until the ten minutes are over.`,
  disarmed: (why: DisarmedBy): string => `${LOG_PREFIX} disarmed (${why}).`,
  /**
   * How the view's following of a message the bridge sent ended, as the agents strip's lines say it of a press: the row
   * found and the move made, the row not drawn within `rowWaitMs`, a move refused (`refused` is handed closed words
   * alone, never the engine's own text), no such call in this Claude Code, a move that failed.
   */
  view: {
    followed: `${LOG_PREFIX} the view followed the message the bridge sent.`,
    undrawn: `${LOG_PREFIX} the message the bridge sent was not drawn within five seconds; the view stays where it is.`,
    refused: (kind: string): string => `${LOG_PREFIX} the view did not follow the message the bridge sent: ${kind}.`,
    unavailable: `${LOG_PREFIX} this Claude Code has no way to move the view; it stays where it is.`,
    failed: `${LOG_PREFIX} moving the view to the message the bridge sent failed; it stays where it is.`,
  },
} as const

/** The line a note of a read is logged as. */
export function noteLine(note: Note): string {
  switch (note.kind) {
    case 'appended': return logLine.appended(note.separator)
    case 'bare': return logLine.bare(note.sentence)
    case 'seen': return logLine.seen(note.sentence)
    case 'late': return logLine.late(note.sentence)
    case 'go': return logLine.goRefused(note.sentence)
    case 'install': return logLine.installRefused(note.sentence)
    case 'spent': return logLine.spent(note.sentence)
    case 'stopped': return logLine.afterStop(note.sentence)
    case 'waiting': return logLine.waiting(note.sentence)
    case 'whispered': return logLine.whispered(note.sentence)
    case 'marked': return logLine.marked(note.sentence)
    case 'moved': return logLine.moved(note.sentence)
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
  inserted: `${LOG_PREFIX} took a whisper out from inside a draft and put the draft back (inserted).`,
  refused: `${LOG_PREFIX} the box kept a whisper it was asked to give up (refused).`,
}
