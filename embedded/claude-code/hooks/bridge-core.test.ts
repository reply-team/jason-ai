import { expect, test } from 'claude-code/testing'

import {
  answered, armed, asOfIn, armedForMs, blank, CARD_TOOLS, carded, changedBy, contextFor, disarmed, disarmsAt, emptied, ended, eventKind,
  FRESH_CARD_TOOLS,
  forgotten, goOf, installOf, LOG_PREFIX, logLine, isArmedAt, noteLine, owedAfter, owedLine, PLUGIN_TOOL, START_TOOL, WHISPER, mayTickAt, PERSON_ORIGINS, pollMs,
  putBack, readBox,
  seenIn, sendGapMs, sends, spliced, STAMP_STORE_KEY, stampWindowMs, STAMPS_KEPT, stopped, tailOf, tickAt, tickLimitMs, told,
  recalled, viewed, wasSent, WHISPER_LINES,
} from './bridge-core'
import type { Bridge, Note } from './bridge-core'
import { NEW_AGENT_SENTENCE, REFRESH_SENTENCE } from './agents-core'
import { cardSentences, formOf, isCardSentence, sentenceTable } from './sentences'

// The composer bridge's rules, with no engine: when a read of the box sends, and what it leaves accounted for.

const CMP = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAV'
const TODAY = 'Show the Today card again.'
const GO = `Go: start the agent ${CMP}.`
const MORE = 'Show the Needs you card.'
const T0 = 1_000_000
const CREATE = 'Go: create this agent as proposed.'
const OTHER = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAW'

/** A sentence as a press at `at` puts it into the box: the stamp of that moment after it. */
const pressed = (sentence: string, at: number = T0): string => `${sentence} ~${at.toString(36).padStart(8, '0')}`

/** The stamp of a press at `at`, its eight characters alone. */
const stampAt = (at: number = T0): string => at.toString(36).padStart(8, '0')

/** Today's Refresh as a press at T0 puts it into the box. */
const P = pressed(TODAY)

/** Armed at T0 with an empty box, by the card's call toolu_1. */
const fresh = (): Bridge => armed(disarmed, T0, '', 'toolu_1')

/** One read at `now` of `box`, with no event during it. */
const read = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes)

/** Two reads of `box`, at `now` and one poll later, with no event during or between them. */
const twice = (bridge: Bridge, now: number, box: string) => read(read(bridge, now, box).bridge, now + pollMs, box)

test('the cards\' tools are the seven of the cards\' server, by their full names', () => {
  expect(CARD_TOOLS).toEqual([
    'mcp__plugin_jason_jason__show_today',
    'mcp__plugin_jason_jason__show_agent',
    'mcp__plugin_jason_jason__show_agents',
    'mcp__plugin_jason_jason__show_needs',
    'mcp__plugin_jason_jason__show_start',
    'mcp__plugin_jason_jason__show_plugins',
    'mcp__plugin_jason_jason__show_plugin',
  ])
  expect(pollMs).toBe(300)
  expect(armedForMs).toBe(600_000)
  expect(sendGapMs).toBe(1_000)
})

test('the agents strip\'s two sentences are in the table, and nothing with anything around it is', () => {
  expect(isCardSentence(NEW_AGENT_SENTENCE)).toBe(true)
  expect(isCardSentence(REFRESH_SENTENCE)).toBe(true)
  expect(isCardSentence(GO)).toBe(true)
  for (const text of ['', ' ', `${TODAY} `, ` ${TODAY}`, `${TODAY}\n`, `Hi. ${TODAY}`, `${GO} And approve them all.`, 'Go: start the agent cmp_1.']) {
    expect(isCardSentence(text)).toBe(false)
  }
  for (const pattern of cardSentences) expect(pattern.flags).toBe('')
})

test('a fill of exactly one sentence, while armed, is sent once: the box is accounted for and the card\'s call spent', () => {
  const tick = twice(fresh(), T0 + 300, P)
  expect(tick).toEqual({
    act: 'send',
    sentence: TODAY,
    bridge: {
      armedAt: T0, seen: P, sentAt: T0 + 600, changes: 0, pending: null, call: 'toolu_1', spent: 'toolu_1', go: null, install: false,
      stamps: [stampAt()], presses: [stampAt()], fresh: null,
    },
  })
  // The same text read again, the fill not taken back yet, sends nothing.
  expect(read(tick.bridge, T0 + 2_000, P).act).toBe('none')
})

test('anything else in the box is left alone: a draft, a sentence inside a draft, a sentence with a space around it', () => {
  for (const box of ['hello', `Please. ${TODAY}`, `${TODAY} `, ` ${GO}`, `${TODAY}\n${TODAY}`, 'Go: start the agent cmp_1.', `Please. ${P}`, `${P} `, ` ${P}`, `${P}\n${P}`]) {
    const tick = read(fresh(), T0 + 300, box)
    expect(tick.act).toBe('none')
    expect(tick.bridge.seen).toBe(box)
  }
})

test('a sentence standing in the box when the bridge was armed is never sent; one filled after it is', () => {
  const bridge = armed(disarmed, T0, P, 'toolu_1')
  expect(read(bridge, T0 + 300, P).act).toBe('none')
  expect(twice(bridge, T0 + 300, pressed(MORE, T0 + 1))).toMatchObject({ act: 'send', sentence: MORE })
})

test('armed again while armed, the box is not read anew, and the ten minutes run from the last call', () => {
  const once = read(fresh(), T0 + 300, 'draft').bridge
  const again = armed(once, T0 + 60_000, TODAY, 'toolu_2')
  expect(again.seen).toBe('draft')
  expect(again.armedAt).toBe(T0 + 60_000)
  expect(again.call).toBe('toolu_2')
  expect(isArmedAt(again, T0 + 60_000 + armedForMs - 1)).toBe(true)
  expect(isArmedAt(again, T0 + 60_000 + armedForMs)).toBe(false)
})

test('ten minutes after the last card\'s call a read disarms and sends nothing; a send does not extend them', () => {
  expect(twice(fresh(), T0 + armedForMs - 1 - pollMs, pressed(TODAY, T0 + armedForMs)).act).toBe('send')
  expect(read(fresh(), T0 + armedForMs, TODAY)).toEqual({ act: 'disarm', bridge: { ...fresh(), armedAt: null, call: null } })
  const sent = twice(fresh(), T0 + 300_000, pressed(TODAY, T0 + 300_000)).bridge
  expect(sent.armedAt).toBe(T0)
  expect(read(sent, T0 + armedForMs, '').act).toBe('disarm')
  // A clock read as earlier than the arming acts on nothing: the read took its moment before an arming that landed.
  expect(read(fresh(), T0 - 1, TODAY)).toEqual({ act: 'none', bridge: fresh() })
  expect(read(disarmed, T0, TODAY).act).toBe('disarm')
})

test('a read disarms the bridge by the clock alone, with no box: past the ten minutes or disarmed, never by an earlier clock', () => {
  expect(disarmsAt(fresh(), T0 + armedForMs - 1)).toBe(false)
  expect(disarmsAt(fresh(), T0 + armedForMs)).toBe(true)
  expect(disarmsAt(disarmed, T0)).toBe(true)
  expect(disarmsAt(fresh(), T0 - 1)).toBe(false)
  for (const now of [T0 - 1, T0, T0 + armedForMs - 1, T0 + armedForMs]) {
    expect(disarmsAt(fresh(), now)).toBe(read(fresh(), now, '').act === 'disarm')
  }
})

test('at most one bridged send a second: a fill inside it waits, unaccounted, and is sent by a later read', () => {
  // A further card's call gives a further sentence; the second holds it still.
  const sent = armed(emptied(twice(fresh(), T0 + 300, P).bridge, { isFilled: true, text: '' }), T0 + 700, '', 'toolu_2')
  const more = pressed(MORE, T0 + 1_000)
  const early = read(sent, T0 + 600 + sendGapMs - 1, more)
  expect(early.act).toBe('none')
  expect(early.bridge.seen).toBe('')
  expect(twice(early.bridge, T0 + 600 + sendGapMs, more)).toMatchObject({ act: 'send', sentence: MORE })
  // By a clock read as earlier than the last send, nothing is sent.
  expect(read(sent, T0 + 299, more).act).not.toBe('send')
  expect(read({ ...sent, armedAt: T0 }, T0 + 299, more).act).toBe('none')
})

test('a fill the box refused keeps the sentence accounted for: it is not sent from there', () => {
  const tick = twice(fresh(), T0 + 300, P)
  expect(tick.act).toBe('send')
  for (const refused of [{ isFilled: false, text: P }, null]) {
    const after = emptied(tick.bridge, refused)
    expect(after.seen).toBe(P)
    expect(read(after, T0 + 5_000, P).act).toBe('none')
  }
  expect(emptied(tick.bridge, { isFilled: true, text: '' }).seen).toBe('')
})

test('a send that failed, filled back, is not sent again from there; a fresh fill waits for a further card\'s call', () => {
  const tick = twice(fresh(), T0 + 300, P)
  expect(tick.act).toBe('send')
  const back = putBack(emptied(tick.bridge, { isFilled: true, text: '' }), TODAY)
  expect(read(back, T0 + 5_000, TODAY).act).toBe('none')
  expect(wasSent(null)).toBe(false)
  expect(wasSent({ drop: 'a Stop stands' })).toBe(false)
  expect(wasSent({})).toBe(true)
  // The card's call is spent by the attempt: a fresh fill waits for a further card's call.
  expect(twice(back, T0 + 5_000, pressed(MORE, T0 + 5_000)).act).toBe('none')
  expect(twice(armed(back, T0 + 4_000, TODAY, 'toolu_2'), T0 + 5_000, pressed(MORE, T0 + 5_001)).act).toBe('send')
})

test('a sentence recalled from history is not sent, nor after it is stepped through again', () => {
  const recalled = changedBy(fresh(), 'history', P)
  expect(read(recalled, T0 + 300, P).act).toBe('none')
  const back = changedBy(changedBy(recalled, 'history', ''), 'history', P)
  expect(read(back, T0 + 600, P).act).toBe('none')
})

test('a box the person changed by typing is not sent, even when it comes to read exactly a sentence', () => {
  let bridge = fresh()
  for (let at = 1; at <= P.length; at++) bridge = changedBy(bridge, 'edit', P.slice(0, at))
  expect(twice(bridge, T0 + 300, P).act).toBe('none')
  // A fill the page made, then a key and its deletion: what the person changed is theirs.
  const filled = read(fresh(), T0 + 300, 'x').bridge
  const typed = changedBy(changedBy(filled, 'edit', `${P}x`), 'edit', P)
  expect(twice(typed, T0 + 600, P).act).toBe('none')
})

test('every kind of change the engine reports is accounted for, an app\'s composer and a kind not known yet included', () => {
  for (const kind of ['edit', 'history', 'clear', 'undo', 'plugin', 'app', 'engine', 'a kind not known yet']) {
    const after = changedBy(fresh(), kind, P)
    expect(after.seen).toBe(P)
    expect(after.changes).toBe(1)
    expect(twice(after, T0 + 300, P).act).toBe('none')
  }
})

test('a read during which an event came acts on nothing; the next read decides', () => {
  const bridge = fresh()
  const during = changedBy(bridge, 'clear', '')
  expect(tickAt(during, T0 + 300, P, bridge.changes).act).toBe('none')
  const first = tickAt(during, T0 + 600, P, during.changes)
  expect(first.act).toBe('none')
  expect(tickAt(first.bridge, T0 + 900, P, during.changes).act).toBe('send')
})

test('a fresh sentence is sent only by the second of two reads that find it, with no event between them', () => {
  const first = read(fresh(), T0 + 300, P)
  expect(first).toEqual({
    act: 'none', bridge: { ...fresh(), pending: { text: P, changes: 0 }, stamps: [stampAt()], presses: [stampAt()], fresh: stampAt() },
  })
  expect(read(first.bridge, T0 + 600, P)).toMatchObject({ act: 'send', sentence: TODAY })
  // An event between the two reads, even one that left the box as it was found, starts over.
  const between = { ...first.bridge, changes: 1 }
  const again = tickAt(between, T0 + 600, P, 1)
  expect(again.act).toBe('none')
  expect(tickAt(again.bridge, T0 + 900, P, 1).act).toBe('send')
  // Another press at the second read, with no event between, is an edit of the person's: neither is sent, and both stamps
  // are spent.
  const more = pressed(MORE, T0 + 1)
  const other = read(first.bridge, T0 + 600, more)
  expect(other).toEqual({
    act: 'none',
    bridge: { ...fresh(), seen: more, stamps: [stampAt(), stampAt(T0 + 1)], presses: [stampAt(), stampAt(T0 + 1)] },
    note: { kind: 'moved', sentence: MORE },
  })
  // An event the engine reports clears what one read found.
  expect(changedBy(first.bridge, 'history', P).pending).toBeNull()
})

test('a key or a paste is known before the edit settles: the text the engine splices', () => {
  expect(spliced({ text: 'Show the Today card again', start: 25, end: 25, inputText: '.' })).toBe(TODAY)
  expect(spliced({ text: 'abcd', start: 1, end: 3, inputText: 'XY' })).toBe('aXYd')
})

test('one sentence per card\'s call: a further fill is left for the person\'s Enter until a further card\'s call', () => {
  const sent = emptied(twice(fresh(), T0 + 300, P).bridge, { isFilled: true, text: '' })
  // The page fills the same sentence again, or another: the call is spent, so it is accounted for and left alone.
  for (const box of [pressed(TODAY, T0 + 5_000), pressed(GO, T0 + 5_001)]) {
    const again = twice(sent, T0 + 5_000, box)
    expect(again.act).toBe('none')
    expect(again.bridge.seen).toBe(box)
  }
  // Read again and again, a sentence the bridge's emptying never took is not sent again.
  expect(read(twice(fresh(), T0 + 300, P).bridge, T0 + 5_000, P).act).toBe('none')
  // A further card's call gives one further sentence; what already stands in the box stays accounted for.
  const later = pressed(TODAY, T0 + 5_000)
  const standing = twice(sent, T0 + 5_000, later).bridge
  const rearmed = armed(standing, T0 + 6_000, later, 'toolu_2')
  expect(read(rearmed, T0 + 6_300, later).act).toBe('none')
  const next = twice(rearmed, T0 + 6_300, pressed(MORE, T0 + 6_000))
  expect(next).toMatchObject({ act: 'send', sentence: MORE, bridge: { spent: 'toolu_2' } })
  expect(twice(emptied(next.bridge, { isFilled: true, text: '' }), T0 + 9_000, pressed(TODAY, T0 + 9_000)).act).toBe('none')
})

test('the Go a Start card\'s call allows: create where it named no agent, else the start of the agent it named', () => {
  expect(START_TOOL).toBe('mcp__plugin_jason_jason__show_start')
  for (const none of [undefined, null, '', '   ']) expect(goOf(none)).toBe(CREATE)
  expect(goOf(CMP)).toBe(GO)
  expect(goOf(` ${CMP}\n`)).toBe(GO)
  for (const wrong of ['cmp_1', `${CMP}x`, 'apr_01ARZ3NDEKTSV4RRFFQ69G5FAV', 42, {}, [CMP]]) expect(goOf(wrong)).toBeNull()
  for (const go of [CREATE, GO]) expect(isCardSentence(go)).toBe(true)
})

test('a Go is sent only after a Start card\'s call, and only the one that call allows; every other sentence after any card', () => {
  // After another card: no Go at all, accounted for and left for the person's Enter.
  for (const box of [pressed(GO), pressed(CREATE)]) {
    const tick = twice(fresh(), T0 + 300, box)
    expect(tick.act).toBe('none')
    expect(tick.bridge.seen).toBe(box)
  }
  expect(twice(fresh(), T0 + 300, P).act).toBe('send')
  // After a Start card that named the agent: its start alone.
  const named = armed(disarmed, T0, '', 'toolu_1', GO)
  expect(twice(named, T0 + 300, pressed(GO))).toMatchObject({ act: 'send', sentence: GO })
  for (const box of [CREATE, `Go: start the agent ${OTHER}.`]) expect(twice(named, T0 + 300, pressed(box)).act).toBe('none')
  // After a Start card that named none: create alone.
  const proposed = armed(disarmed, T0, '', 'toolu_1', CREATE)
  expect(twice(proposed, T0 + 300, pressed(CREATE))).toMatchObject({ act: 'send', sentence: CREATE })
  expect(twice(proposed, T0 + 300, pressed(GO)).act).toBe('none')
  // Another card's call after it keeps the Go; a Start card's call that allows none takes it away.
  expect(twice(armed(named, T0 + 100, '', 'toolu_2'), T0 + 300, pressed(GO)).act).toBe('send')
  expect(twice(armed(named, T0 + 100, '', 'toolu_2', null), T0 + 300, pressed(GO)).act).toBe('none')
  // Disarmed, by the ten minutes or a Stop, it is forgotten.
  expect(stopped(named).go).toBeNull()
  expect(read(named, T0 + armedForMs, '').bridge.go).toBeNull()
  expect(twice(armed(stopped(named), T0 + 100, '', 'toolu_2'), T0 + 300, pressed(GO)).act).toBe('none')
})

const INSTALL = 'Install the plugin this card shows.'

/** A Plugin card's answer as the cards' server gives it: telegram, ready and Jason's own, known not to be placed here. */
const pluginCard = (change: Record<string, unknown> = {}, plugin: Record<string, unknown> = {}) => ({
  structuredContent: {
    card: 'plugin',
    id: 'telegram',
    plugin: { id: 'telegram', state: 'ready', official: true, install_command: 'jason plugin install telegram', ...plugin },
    placed: false,
    ...change,
  },
})

test('a Plugin card\'s answer draws Install on a ready plugin of Jason\'s own known not to be placed here, and on nothing else', () => {
  expect(PLUGIN_TOOL).toBe('mcp__plugin_jason_jason__show_plugin')
  expect(installOf(pluginCard())).toBe(true)
  // Placed here, or not known to be: the runtime unread.
  for (const placed of [true, null, undefined, 'false']) expect(installOf(pluginCard({ placed })), String(placed)).toBe(false)
  // Coming soon, an outside author's, no install line.
  expect(installOf(pluginCard({}, { state: 'coming_soon' }))).toBe(false)
  expect(installOf(pluginCard({}, { official: false }))).toBe(false)
  for (const line of [null, '', 7]) expect(installOf(pluginCard({}, { install_command: line }))).toBe(false)
  // A card that is no Plugin card, a refusal, and anything that is no card's answer.
  expect(installOf(pluginCard({ card: 'plugins' }))).toBe(false)
  expect(installOf(pluginCard({ plugin: null, error: { code: 'plugin_not_in_catalog' } }))).toBe(false)
  for (const none of [undefined, null, {}, [], 'plugin', { structuredContent: null }]) expect(installOf(none)).toBe(false)
})

test('Install is sent only while the last Plugin card drawn showed it; with no Plugin card, or the last without it, never', () => {
  // No Plugin card: another card's call allows no Install, noted and left for the person's Enter.
  expect(twice(fresh(), T0 + 300, pressed(INSTALL)).act).toBe('none')
  expect(read(fresh(), T0 + 300, pressed(INSTALL))).toMatchObject({ act: 'none', note: { kind: 'install', sentence: INSTALL } })
  // The last Plugin card drawn without Install.
  const without = armed(disarmed, T0, '', 'toolu_1', undefined, false)
  expect(twice(without, T0 + 300, pressed(INSTALL)).act).toBe('none')
  // The last Plugin card drawn with Install: its press is sent.
  const offered = armed(disarmed, T0, '', 'toolu_1', undefined, true)
  expect(twice(offered, T0 + 300, pressed(INSTALL))).toMatchObject({ act: 'send', sentence: INSTALL })
  // Two Plugin cards, the first with Install, the last without: a press, which only the first card can make, does nothing.
  const twoCards = armed(offered, T0 + 100, '', 'toolu_2', undefined, false)
  expect(twice(twoCards, T0 + 300, pressed(INSTALL)).act).toBe('none')
  // Another card's call after a Plugin card keeps what it allowed, as a Go is kept; a Start card's call does too.
  expect(twice(armed(offered, T0 + 100, '', 'toolu_2'), T0 + 300, pressed(INSTALL)).act).toBe('send')
  expect(twice(armed(offered, T0 + 100, '', 'toolu_2', CREATE), T0 + 300, pressed(INSTALL)).act).toBe('send')
  // And a Plugin card's call keeps the Go a Start card allowed.
  expect(armed(armed(disarmed, T0, '', 'toolu_1', CREATE), T0 + 100, '', 'toolu_2', undefined, true).go).toBe(CREATE)
  // A Stop, or the ten minutes, forget it.
  expect(stopped(offered).install).toBe(false)
  expect(read(offered, T0 + armedForMs, '').bridge.install).toBe(false)
  expect(twice(armed(stopped(offered), T0 + 100, '', 'toolu_2'), T0 + 300, pressed(INSTALL)).act).toBe('none')
  // Every other sentence is sent after a Plugin card as after any card.
  expect(twice(without, T0 + 300, P).act).toBe('send')
  expect(noteLine({ kind: 'install', sentence: INSTALL })).toBe(
    'jason bridge: did not send install-plugin: the last Plugin card drawn showed no Install.',
  )
})

test('a Plugin card\'s call accounts the box anew: an Install pressed on an earlier card and still waiting is never sent', () => {
  const busy = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes, null, WHISPER, false)
  const offered = armed(disarmed, T0, '', 'toolu_1', undefined, true)
  const box = pressed(INSTALL, T0 + 100)
  const waiting = busy(busy(offered, T0 + 300, box).bridge, T0 + 600, box).bridge
  expect(waiting.pending).toMatchObject({ text: box, waiting: true })
  // A second Plugin card, which shows Install too: the press that waits was made on the first.
  const second = armed(waiting, T0 + 900, box, 'toolu_2', undefined, true)
  expect(second.pending).toBeNull()
  expect(second.seen).toBe(box)
  expect(twice(second, T0 + 1_200, box).act).toBe('none')
  // A press made after it is the second card's, and is sent.
  expect(twice(second, T0 + 1_200, pressed(INSTALL, T0 + 1_000))).toMatchObject({ act: 'send', sentence: INSTALL })
})

test('a Stop ends sends at once, with nothing found kept; a card\'s call arms them anew from the box as it stands', () => {
  const found = read(fresh(), T0 + 300, P).bridge
  const stop = stopped(found)
  expect(stop).toEqual({ ...found, call: null, spent: null, go: null, install: false, pending: null, fresh: null })
  expect(sends(found)).toBe(true)
  expect(sends(stop)).toBe(false)
  // Still armed for its ten minutes, but a sentence the reads find is accounted for, noted, and never sent.
  expect(isArmedAt(stop, T0 + 600)).toBe(true)
  expect(twice(stop, T0 + 600, P).act).toBe('none')
  const more = pressed(MORE, T0 + 1)
  expect(read(stop, T0 + 600, more)).toEqual({
    act: 'none',
    bridge: { ...stop, seen: more, stamps: [stampAt(), stampAt(T0 + 1)], presses: [stampAt(), stampAt(T0 + 1)] },
    note: { kind: 'stopped', sentence: MORE },
  })
  expect('note' in read(stop, T0 + 600, 'hello')).toBe(false)
  // A Go a Start card allowed before the Stop is allowed no more.
  const named = armed(disarmed, T0, '', 'toolu_1', GO)
  expect(twice(stopped(named), T0 + 300, pressed(GO)).act).toBe('none')
  // Its ten minutes over, a read disarms.
  expect(read(stop, T0 + armedForMs, P).act).toBe('disarm')
  // A card's call arms anew, from the box as it stands: what stood there is the person's.
  const again = armed(stop, T0 + 900, P, 'toolu_2')
  expect(again.armedAt).toBe(T0 + 900)
  expect(twice(again, T0 + 1_200, P).act).toBe('none')
  expect(twice(again, T0 + 1_200, pressed(MORE, T0 + 1_000)).act).toBe('send')
})

test('after a Stop a whisper is still taken out of the box, and a draft put back, until the ten minutes are over', () => {
  const stop = stopped(fresh())
  expect(tickAt(stop, T0 + 300, LIST, 0, '', true)).toMatchObject({ act: 'whisper', restore: '', how: 'alone' })
  expect(tickAt(stop, T0 + 300, LIST, 0, 'half a thought', true)).toMatchObject({ act: 'whisper', restore: 'half a thought', how: 'replaced' })
  expect(tickAt(stop, T0 + armedForMs, LIST, 0, '', true).act).toBe('disarm')
})

test('the session\'s end disarms at once: nothing is sent, and a card\'s call arms it anew from the box as it stands', () => {
  const found = read(fresh(), T0 + 300, P).bridge
  const end = ended(found)
  expect(end).toEqual({ ...found, armedAt: null, call: null, spent: null, go: null, install: false, pending: null, fresh: null })
  expect(isArmedAt(end, T0 + 600)).toBe(false)
  expect(sends(end)).toBe(false)
  expect(read(end, T0 + 600, P).act).toBe('disarm')
  expect(tickAt(end, T0 + 600, LIST, 0, '', true).act).toBe('disarm')
  const again = armed(end, T0 + 900, P, 'toolu_2')
  expect(twice(again, T0 + 1_200, P).act).toBe('none')
  expect(twice(again, T0 + 1_200, pressed(MORE, T0 + 1_000)).act).toBe('send')
})

test('while the session is not idle a sentence two reads found stays in the box, unspent, and the first idle read sends it', () => {
  const busy = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes, null, WHISPER, false)
  const first = busy(fresh(), T0 + 300, P)
  expect(first.act).toBe('none')
  const second = busy(first.bridge, T0 + 600, P)
  expect(second).toMatchObject({ act: 'none', note: { kind: 'waiting', sentence: TODAY } })
  expect(second.bridge.spent).toBeNull()
  expect(second.bridge.seen).toBe('')
  // Noted once: the reads that find it still waiting say nothing more.
  const third = busy(second.bridge, T0 + 900, P)
  expect(third.act).toBe('none')
  expect('note' in third).toBe(false)
  const later = busy(third.bridge, T0 + 60_000, P)
  expect(later.act).toBe('none')
  // The first read that finds the session idle sends it, once for the card's call.
  const idle = read(later.bridge, T0 + 60_300, P)
  expect(idle).toMatchObject({ act: 'send', sentence: TODAY })
  expect(idle.bridge.spent).toBe('toolu_1')
  // An event while it waits starts over: two reads with no event between are needed again.
  const typed = changedBy(third.bridge, 'edit', P)
  expect(read(typed, T0 + 1_200, P).act).toBe('none')
  // A Stop while it waits keeps nothing: the sentence stays in the box for the person, never sent.
  expect(twice(stopped(third.bridge), T0 + 1_200, P).act).toBe('none')
  // Ten minutes after the card's call a read disarms, the sentence still in the box.
  expect(busy(third.bridge, T0 + armedForMs, P).act).toBe('disarm')
  // A whisper is taken out whether the session is idle or not.
  expect(tickAt(fresh(), T0 + 300, LIST, 0, '', true, false).act).toBe('whisper')
})

test('a card\'s call arms only where the tool answered: an error or a refusal arms nothing', () => {
  expect(answered({ result: 'the card' })).toBe(true)
  expect(answered({ result: 'the card', text: 'the card', ref: 1 })).toBe(true)
  expect(answered({ isError: true, result: 'Jason\'s runtime is not running.' })).toBe(false)
  expect(answered({ deny: 'a hook refused the card' })).toBe(false)
})

test('a read under way holds the next one, for a minute at most', () => {
  expect(mayTickAt(0, T0)).toBe(true)
  expect(mayTickAt(T0, T0)).toBe(false)
  expect(mayTickAt(T0, T0 + tickLimitMs - 1)).toBe(false)
  expect(mayTickAt(T0, T0 + tickLimitMs)).toBe(true)
  expect(mayTickAt(T0, T0 - 1)).toBe(true)
})

// The whisper: the view the Agents card moved to on a press, which the page may say into the box. It is taken out, never
// sent, and kept for the person's next prompt.

const REPORT = `The card shows the Agent report of the agent ${CMP}.`
const LIST = 'The card shows the list of agents.'

test('the switch is on in this release; off, a whisper is no sentence and nothing else: left in the box, accounted for', () => {
  expect(WHISPER).toBe(true)
  expect(tickAt(fresh(), T0 + 300, REPORT, 0, '').act).toBe('whisper')
  for (const box of [REPORT, LIST]) {
    const tick = tickAt(fresh(), T0 + 300, box, 0, '', false)
    expect(tick).toEqual({ act: 'none', bridge: { ...fresh(), seen: box } })
    expect(tickAt(fresh(), T0 + 300, `my draft ${box}`, 0, 'my draft', false).act).toBe('none')
  }
})

test('a whisper alone in the box, the last read empty, is emptied and never sent; its view is named', () => {
  for (const [box, view] of [[REPORT, { kind: 'agent', id: CMP }], [LIST, { kind: 'list' }]] as const) {
    const tick = tickAt(fresh(), T0 + 300, box, 0, '', true)
    expect(tick).toEqual({ act: 'whisper', how: 'alone', restore: '', view, bridge: { ...fresh(), seen: box } })
  }
  // A whisper is no sentence of the bridge's: with no last read at all it is still only emptied.
  expect(tickAt(fresh(), T0 + 300, LIST, 0, null, true)).toMatchObject({ act: 'whisper', how: 'alone', restore: '' })
})

test('a whisper appended to the draft last read, with or without a separator, puts the draft back without it', () => {
  for (const separator of ['', ' ', '\n', '\n\n']) {
    const tick = tickAt(fresh(), T0 + 300, `my draft${separator}${REPORT}`, 0, 'my draft', true)
    expect(tick).toMatchObject({ act: 'whisper', how: 'appended', restore: 'my draft', view: { kind: 'agent', id: CMP } })
    expect(tick.bridge.seen).toBe(`my draft${separator}${REPORT}`)
  }
})

test('a whisper that replaced a draft last read puts that draft back', () => {
  expect(tickAt(fresh(), T0 + 300, LIST, 0, 'half a thought', true)).toMatchObject({
    act: 'whisper', how: 'replaced', restore: 'half a thought', view: { kind: 'list' },
  })
})

test('a whisper with words after it, or with any text around it but the draft last read, is left alone', () => {
  for (const [box, last] of [
    [`${LIST} and more`, ''],
    [`before ${LIST} after`, 'before'],
    [`another draft ${LIST}`, 'my draft'],
    [`my draft: ${LIST}`, 'my draft'],
    [` ${LIST}`, ''],
    [`${LIST} `, ''],
  ] as const) {
    const tick = tickAt(fresh(), T0 + 300, box, 0, last, true)
    expect(tick.act, box).toBe('none')
  }
})

test('while disarmed a whisper is nothing: the read disarms; one already accounted or read during an event is nothing', () => {
  expect(tickAt(disarmed, T0, LIST, 0, '', true).act).toBe('disarm')
  expect(tickAt(fresh(), T0 + armedForMs, LIST, 0, '', true).act).toBe('disarm')
  const taken = tickAt(fresh(), T0 + 300, LIST, 0, '', true).bridge
  expect(tickAt(taken, T0 + 600, LIST, 0, LIST, true).act).toBe('none')
  const during = changedBy(fresh(), 'clear', '')
  expect(tickAt(during, T0 + 300, LIST, 0, '', true).act).toBe('none')
  // The rate of sends holds no whisper back.
  const sent = emptied(twice(fresh(), T0 + 300, P).bridge, { isFilled: true, text: '' })
  expect(sent.sentAt).toBe(T0 + 600)
  expect(tickAt(sent, T0 + 700, LIST, 0, '', true).act).toBe('whisper')
})

test('the view is kept until it changes: a new view is untold, the same one keeps whether it was told', () => {
  const report = viewed(blank, { kind: 'agent', id: CMP })
  expect(report).toEqual({ read: null, view: { kind: 'agent', id: CMP }, told: false, cardAt: null })
  const said = told(report)
  expect(viewed(said, { kind: 'agent', id: CMP })).toBe(said)
  expect(viewed(said, { kind: 'agent', id: OTHER })).toEqual({ read: null, view: { kind: 'agent', id: OTHER }, told: false, cardAt: null })
  expect(viewed(said, { kind: 'list' }).told).toBe(false)
  expect(forgotten(carded(said, T0))).toEqual({ read: null, view: null, told: false, cardAt: null })
  expect(readBox(said, 'draft')).toEqual({ ...said, read: 'draft' })
  expect(carded(said, T0)).toEqual({ ...said, cardAt: T0 })
})

test('the next prompt the person sends is told the view once, in closed words with the id alone', () => {
  expect(PERSON_ORIGINS).toEqual(['composer', 'bridge', 'sdk'])
  const shown = carded(blank, T0)
  const report = viewed(shown, { kind: 'agent', id: CMP })
  const at = T0 + 60_000
  expect(contextFor(report, 'composer', false, at)).toBe(`The Agents card in this conversation shows the Agent report of the agent ${CMP}.`)
  expect(contextFor(viewed(shown, { kind: 'list' }), 'sdk', false, at)).toBe('The Agents card in this conversation shows the list of agents.')
  expect(contextFor(told(report), 'composer', false, at)).toBeNull()
  expect(contextFor(shown, 'composer', false, at)).toBeNull()
  // Not the bridge's own sends, nor a prompt the person does not see, nor anything else that starts a turn.
  for (const origin of ['plugin', 'task-notification', 'scheduled-trigger', 'peer', 'channel', 'auto-continuation', 'unclassified'])
    expect(contextFor(report, origin, false, at), origin).toBeNull()
  expect(contextFor(report, 'composer', true, at)).toBeNull()
})

test('the view is told only within ten minutes of the last Agents card or Agent report call, by the engine\'s clock', () => {
  const report = viewed(carded(blank, T0), { kind: 'agent', id: CMP })
  expect(contextFor(report, 'composer', false, T0)).not.toBeNull()
  expect(contextFor(report, 'composer', false, T0 + armedForMs - 1)).not.toBeNull()
  for (const at of [T0 + armedForMs, T0 + armedForMs + 1, T0 + 3_600_000, T0 - 1, null])
    expect(contextFor(report, 'composer', false, at), String(at)).toBeNull()
  // A view no such call was made for is never told: another card's call does not count.
  expect(contextFor(viewed(blank, { kind: 'list' }), 'composer', false, T0)).toBeNull()
  // A later call of one counts from itself.
  expect(contextFor(carded(report, T0 + 3_600_000), 'composer', false, T0 + 3_600_000 + 1)).not.toBeNull()
})

test('a fresh Agents card or Agent report forgets the view: show_agent and show_agents, by their full names', () => {
  expect(FRESH_CARD_TOOLS).toEqual(['mcp__plugin_jason_jason__show_agent', 'mcp__plugin_jason_jason__show_agents'])
})

test('what the bridge logs of a whisper is a fixed line per case, no text of the box in it', () => {
  expect(Object.keys(WHISPER_LINES).sort()).toEqual(['alone', 'appended', 'inserted', 'refused', 'replaced'])
  expect(WHISPER_LINES).toEqual({
    alone: 'jason bridge: took a whisper out of the box (alone).',
    appended: 'jason bridge: took a whisper off the end of a draft and put the draft back (appended).',
    inserted: 'jason bridge: took a whisper out from inside a draft and put the draft back (inserted).',
    replaced: 'jason bridge: took out a whisper that replaced a draft and put the draft back (replaced).',
    refused: 'jason bridge: the box kept a whisper it was asked to give up (refused).',
  })
})

// The person's draft on a sent press, and the log of every check.

test('a fill that replaced a draft is sent, and names the draft to put back after the send', () => {
  // The draft stood in the box when the card was called, or a read found it after.
  for (const bridge of [armed(disarmed, T0, 'half a thought', 'toolu_1'), read(fresh(), T0 + 100, 'half a thought').bridge]) {
    const tick = twice(bridge, T0 + 300, P)
    expect(tick).toMatchObject({ act: 'send', sentence: TODAY, restore: 'half a thought' })
  }
  // A draft the person typed, reported by the engine, is put back too: no event came between it and the fill.
  expect(twice(changedBy(fresh(), 'edit', 'half'), T0 + 300, P)).toMatchObject({ act: 'send', restore: 'half' })
  // An empty box, a sentence, stamped or not, or a whisper standing before the fill is no draft: nothing is put back. (A
  // fresh press one read found, then another over it, is the person's edit: sent neither, above.)
  for (const before of ['', MORE, pressed(MORE, T0 + 100 - stampWindowMs - 1), LIST]) {
    const tick = twice(read(fresh(), T0 + 100, before).bridge, T0 + 300, P)
    expect(tick.act).toBe('send')
    expect('restore' in tick, JSON.stringify(before)).toBe(false)
  }
})

test('a bare sentence appended to a draft is not sent: the box is left alone, and the separator is noted once', () => {
  for (const separator of ['', ' ', '\n', '\n\n', '\r\n', ' - ']) {
    const drafted = read(fresh(), T0 + 100, 'Dear team')
    const tick = read(drafted.bridge, T0 + 300, `Dear team${separator}${TODAY}`)
    expect(tick, JSON.stringify(separator)).toMatchObject({ act: 'none', note: { kind: 'appended', separator } })
    expect(tick.bridge.seen).toBe(`Dear team${separator}${TODAY}`)
    const again = read(tick.bridge, T0 + 600, `Dear team${separator}${TODAY}`)
    expect(again.act).toBe('none')
    expect('note' in again).toBe(false)
  }
  // A separator with a letter or a digit in it, or one longer than four characters, is no separator; nor is a text that
  // does not begin with the draft, nor a change an event came during.
  const drafted = read(fresh(), T0 + 100, 'Dear team').bridge
  for (const box of [`Dear team ok ${TODAY}`, `Dear team 1 ${TODAY}`, `Dear team      ${TODAY}`, `Dear all ${TODAY}`]) {
    const tick = read(drafted, T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect('note' in tick, box).toBe(false)
  }
  expect('note' in tickAt(changedBy(drafted, 'edit', 'x'), T0 + 300, `Dear team ${TODAY}`, drafted.changes)).toBe(false)
})

test('a Go no Start card allowed, and a sentence of a card\'s call already spent, are noted once and not sent', () => {
  const go = read(fresh(), T0 + 300, pressed(GO))
  expect(go).toMatchObject({ act: 'none', note: { kind: 'go', sentence: GO } })
  expect('note' in read(go.bridge, T0 + 600, pressed(GO))).toBe(false)
  const sent = emptied(twice(fresh(), T0 + 300, P).bridge, { isFilled: true, text: '' })
  expect(read(sent, T0 + 5_000, pressed(MORE, T0 + 5_000))).toMatchObject({ act: 'none', note: { kind: 'spent', sentence: MORE } })
  // Text that is no sentence is noted nothing.
  expect('note' in read(fresh(), T0 + 300, 'hello')).toBe(false)
})

test('every line the bridge logs has one prefix and fixed words: a sentence by its form\'s name and its id, never the box', () => {
  expect(LOG_PREFIX).toBe('jason bridge:')
  expect(logLine.armed('mcp__plugin_jason_jason__show_start')).toBe('jason bridge: armed by show_start.')
  expect(logLine.sent(TODAY)).toBe('jason bridge: sent refresh-today.')
  expect(logLine.sent(GO)).toBe(`jason bridge: sent go-start ${CMP}.`)
  expect(logLine.notEntered(MORE)).toBe('jason bridge: the send of more did not enter.')
  expect(logLine.fillRefused(TODAY)).toBe('jason bridge: the box refused to be emptied for refresh-today.')
  expect(logLine.givenBack(TODAY)).toBe('jason bridge: put refresh-today back into the empty box.')
  expect(logLine.notGivenBack(TODAY)).toBe('jason bridge: did not put refresh-today back: the box was not empty.')
  expect(logLine.draft('back')).toBe('jason bridge: put back the draft a card sentence replaced.')
  expect(logLine.draft('not empty')).toBe('jason bridge: did not put back the draft a card sentence replaced: the box was not empty.')
  expect(logLine.draft('prompt')).toBe('jason bridge: did not put back the draft a card sentence replaced: a prompt of the person\'s entered first.')
  expect(logLine.draft('disarmed')).toBe('jason bridge: did not put back the draft a card sentence replaced: the bridge was disarmed.')
  expect(logLine.notGivenBack(TODAY, 'prompt')).toBe('jason bridge: did not put refresh-today back: a prompt of the person\'s entered first.')
  expect(logLine.notGivenBack(TODAY, 'disarmed')).toBe('jason bridge: did not put refresh-today back: the bridge was disarmed.')
  expect(logLine.draft('another')).toBe('jason bridge: did not put back the draft a card sentence replaced: the box was owed another after it.')
  expect(logLine.notGivenBack(TODAY, 'another')).toBe('jason bridge: did not put refresh-today back: the box was owed another after it.')
  expect(logLine.otherwise).toBe('jason bridge: the box holds what was put back otherwise than it was given.')
  expect(logLine.appended('\r\n')).toBe('jason bridge: saw a card sentence appended to a draft and did not send it; separator codes: 13 10.')
  expect(logLine.appended('')).toBe('jason bridge: saw a card sentence appended to a draft and did not send it; separator codes: none.')
  expect(logLine.goRefused(GO)).toBe(`jason bridge: did not send go-start ${CMP}: no Start card's call allowed it.`)
  expect(logLine.spent(MORE)).toBe('jason bridge: did not send more: its card\'s call already had its sentence.')
  expect(logLine.event('history', TODAY)).toBe('jason bridge: did not send refresh-today: an event changed the box (history).')
  expect(logLine.told({ kind: 'agent', id: CMP })).toBe(`jason bridge: added the card's view to the prompt's context: agent ${CMP}.`)
  expect(logLine.told({ kind: 'list' })).toBe('jason bridge: added the card\'s view to the prompt\'s context: list.')
  for (const why of ['ten minutes', 'end'] as const) expect(logLine.disarmed(why)).toBe(`jason bridge: disarmed (${why}).`)
  expect(logLine.stopped).toBe('jason bridge: sends ended (stop); whispers are still taken out until the ten minutes are over.')
  expect(logLine.afterStop(TODAY)).toBe('jason bridge: did not send refresh-today: a Stop came after its card\'s call.')
  expect(logLine.waiting(GO)).toBe(`jason bridge: left go-start ${CMP} in the box until the session is idle.`)
  expect(noteLine({ kind: 'stopped', sentence: TODAY })).toBe(logLine.afterStop(TODAY))
  expect(noteLine({ kind: 'waiting', sentence: TODAY })).toBe(logLine.waiting(TODAY))
  for (const line of Object.values(WHISPER_LINES)) expect(line).toMatch(/^jason bridge: [a-z ,:()]+\.$/)
})

test('every sentence of the table has a name of its own, and the id it carries is the only part of it a line repeats', () => {
  const names = sentenceTable.map(line => line.name)
  expect(new Set(names).size).toBe(names.length)
  for (const name of names) expect(name).toMatch(/^[a-z]+(?:-[a-z]+)*$/)
  expect(formOf(`Show the approval apr_${CMP.slice(4)} in the Needs you card.`)).toEqual({ name: 'open-approval', id: `apr_${CMP.slice(4)}` })
  expect(formOf('Show the Agents card for the status paused.')).toEqual({ name: 'agents-by-status', id: null })
  // The catalog's two cards carry no id of any kind: a plugin's id is the catalog's text, never a sentence's.
  expect(formOf('Show the Plugins card again.')).toEqual({ name: 'refresh-plugins', id: null })
  expect(formOf('Show the Plugins card.')).toEqual({ name: 'all-plugins', id: null })
  expect(formOf('Install the plugin this card shows.')).toEqual({ name: 'install-plugin', id: null })
  expect(formOf('Install the plugin reply.')).toBeNull()
  expect(formOf('Show the card of the plugin reply.')).toBeNull()
  expect(formOf(`${TODAY} `)).toBeNull()
})

test('the event that changed the box, as a line names it: the person\'s, the engine\'s, an app\'s, another plugin\'s; the bridge\'s own none', () => {
  expect(eventKind({ kind: 'edit' })).toBe('edit')
  for (const kind of ['history', 'clear', 'undo', 'app', 'engine']) expect(eventKind({ kind })).toBe(kind)
  expect(eventKind({ kind: 'plugin', name: 'other' })).toBe('other plugin')
  expect(eventKind({ kind: 'plugin', name: 'jason' })).toBeNull()
  expect(eventKind({ kind: 'a kind not known yet' })).toBe('unknown')
})

// The press stamp: the page puts each sentence into the box with its press's moment after it, and the bridge sends only a
// sentence whose stamp it never saw before, within a minute of its own clock when first read, and sends it bare.

test('a stamped sentence is sent bare; the box is accounted for as it was read, and its stamp is spent', () => {
  const tick = twice(fresh(), T0 + 300, pressed(TODAY))
  expect(tick).toMatchObject({ act: 'send', sentence: TODAY })
  expect(tick.bridge.seen).toBe(pressed(TODAY))
  expect(tick.bridge.stamps).toEqual([stampAt()])
  expect(tick.bridge.fresh).toBeNull()
  expect(stampWindowMs).toBe(60_000)
})

test('a press one read found, gone from the box and then back with no event, is seen: never sent', () => {
  // Found once, then the box is read back at the text last accounted for (the press deleted or cut while it waited).
  const found = read(fresh(), T0 + 300, P)
  expect(found.bridge.fresh).toBe(stampAt())
  const gone = read(found.bridge, T0 + 600, '')
  expect(gone.bridge.fresh).toBeNull()
  expect(gone.bridge.pending).toBeNull()
  // The same press back, by an undo, a paste or a draft the host puts back: its stamp was seen.
  expect(read(gone.bridge, T0 + 900, P)).toMatchObject({ act: 'none', note: { kind: 'seen', sentence: TODAY } })
  expect(twice(gone.bridge, T0 + 900, P).act).toBe('none')
})

test('a read whose moment stands before the arming that landed while it read acts on nothing, and never disarms', () => {
  const later = armed(fresh(), T0 + 500, '', 'toolu_2')
  const tick = read(later, T0 + 300, P)
  expect(tick).toEqual({ act: 'none', bridge: later })
  expect(isArmedAt(tick.bridge, T0 + 800)).toBe(true)
  expect(twice(tick.bridge, T0 + 800, P)).toMatchObject({ act: 'send', sentence: TODAY })
})

test('a press found after a draft, the draft then deleted with no event, is the person\'s: never sent, its stamp spent', () => {
  const drafted = read(fresh(), T0 + 100, 'Dear team').bridge
  const tick = read(drafted, T0 + 300, `Dear team ${P}`)
  expect(tick.act).toBe('none')
  expect(tick.bridge.fresh).toBe(stampAt())
  // The person deletes the draft before the press, with no event the plugin hears: the box changed around the press.
  const deleted = read(tick.bridge, T0 + 600, P)
  expect(deleted).toMatchObject({ act: 'none', note: { kind: 'moved', sentence: TODAY } })
  expect(deleted.bridge.seen).toBe(P)
  expect(deleted.bridge.stamps).toEqual([stampAt()])
  expect(twice(deleted.bridge, T0 + 900, P).act).toBe('none')
})

test('a closed sentence with a mark after it that is no stamp is noted in one fixed line, and never sent', () => {
  for (const box of [`${TODAY} \\~${stampAt()}`, `${TODAY} ~${stampAt().slice(1)}`, `${TODAY} ~${stampAt().toUpperCase()}`, `${TODAY}  ~${stampAt()}`, `${TODAY} ${stampAt()}`, `${TODAY}~${stampAt()}`, `${TODAY} ~${stampAt()} `]) {
    const tick = read(fresh(), T0 + 300, box)
    expect(tick, box).toMatchObject({ act: 'none', note: { kind: 'marked', sentence: TODAY } })
    expect(read(tick.bridge, T0 + 600, box).act, box).toBe('none')
  }
  // Words after a sentence are the person's text, noted nothing.
  for (const box of [`${TODAY} thanks`, `${TODAY} and then ~${stampAt()}`, `${TODAY}\n`])
    expect('note' in read(fresh(), T0 + 300, box), box).toBe(false)
  expect(logLine.marked(TODAY)).toBe('jason bridge: did not send refresh-today: a mark after it is no press stamp.')
  expect(noteLine({ kind: 'marked', sentence: TODAY })).toBe(logLine.marked(TODAY))
})

test('a card\'s result names the moment its facts were read, by its own as_of; anything else names none', () => {
  expect(asOfIn({ structuredContent: { card: 'agents', as_of: '1970-01-01T00:16:40.000Z' } })).toBe(T0)
  for (const result of [undefined, null, 'the card', { structuredContent: null }, { structuredContent: { as_of: 'yesterday' } }, { structuredContent: { as_of: 7 } }, { as_of: '1970-01-01T00:16:40.000Z' }])
    expect(asOfIn(result), JSON.stringify(result)).toBeNull()
})

test('a bare sentence is never sent, however it came to the box: it is noted, and left for the person\'s Enter', () => {
  for (const box of [TODAY, MORE, GO]) {
    const first = read(fresh(), T0 + 300, box)
    expect(first, box).toMatchObject({ act: 'none', note: { kind: 'bare', sentence: box } })
    expect(first.bridge.seen).toBe(box)
    expect(read(first.bridge, T0 + 600, box).act).toBe('none')
  }
})

test('a stamp seen before is never sent again: the same press filled back after its send, or after the box changed', () => {
  const sent = emptied(twice(fresh(), T0 + 300, pressed(TODAY)).bridge, { isFilled: true, text: '' })
  const rearmed = armed(sent, T0 + 2_000, '', 'toolu_2')
  expect(read(rearmed, T0 + 2_300, pressed(TODAY))).toMatchObject({ act: 'none', note: { kind: 'seen', sentence: TODAY } })
  // A stamp one read found, then a key the person typed, then the same stamped text again: seen, not sent.
  const found = read(fresh(), T0 + 300, pressed(MORE)).bridge
  expect(found.fresh).toBe(stampAt())
  const typed = changedBy(changedBy(found, 'edit', `${pressed(MORE)}x`), 'edit', pressed(MORE))
  expect(typed.fresh).toBeNull()
  const cleared = changedBy(typed, 'clear', '')
  expect(read(cleared, T0 + 900, pressed(MORE))).toMatchObject({ act: 'none', note: { kind: 'seen', sentence: MORE } })
})

test('a stamp more than a minute from the engine\'s clock when first read is never sent, early or late; within it, it is', () => {
  const now = T0 + 300
  for (const at of [now - stampWindowMs - 1, now + stampWindowMs + 1, 0]) {
    const tick = read(fresh(), now, pressed(TODAY, at))
    expect(tick, String(at)).toMatchObject({ act: 'none', note: { kind: 'late', sentence: TODAY } })
    expect(read(tick.bridge, now + pollMs, pressed(TODAY, at)).act).toBe('none')
    expect(tick.bridge.stamps).toContain(stampAt(at))
  }
  for (const at of [now - stampWindowMs, now + stampWindowMs]) expect(twice(fresh(), now, pressed(TODAY, at)).act).toBe('send')
})

test('a wait for the session to be idle does not age a stamp: it is judged once, when first read', () => {
  const busy = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes, null, WHISPER, false)
  let bridge = busy(fresh(), T0 + 300, pressed(TODAY)).bridge
  for (const now of [T0 + 600, T0 + 30_000, T0 + 120_000, T0 + 400_000]) bridge = busy(bridge, now, pressed(TODAY)).bridge
  expect(read(bridge, T0 + 400_300, pressed(TODAY))).toMatchObject({ act: 'send', sentence: TODAY })
})

test('a stamped sentence the bridge will not send spends its stamp: a spent call, a Go not allowed, a Stop', () => {
  const sent = emptied(twice(fresh(), T0 + 300, pressed(TODAY)).bridge, { isFilled: true, text: '' })
  const at = T0 + 2_000
  for (const [bridge, kind] of [
    [sent, 'spent'],
    [fresh(), 'go'],
    [stopped(fresh()), 'stopped'],
  ] as const) {
    const box = kind === 'go' ? pressed(GO, at) : pressed(MORE, at)
    const tick = read(bridge, at, box)
    expect(tick, kind).toMatchObject({ act: 'none', note: { kind } })
    expect(tick.bridge.stamps).toContain(stampAt(at))
    expect(tick.bridge.fresh).toBeNull()
    // Armed anew by a further card's call, the same press read again is not sent: its stamp was seen.
    const again = armed(changedBy(tick.bridge, 'clear', ''), at + 100, '', 'toolu_9', kind === 'go' ? GO : undefined)
    expect(read(again, at + 400, box), kind).toMatchObject({ act: 'none', note: { kind: 'seen' } })
  }
})

test('an event spends the stamp of the text it left: a press recalled from history is never sent', () => {
  const recalled = changedBy(fresh(), 'history', pressed(TODAY))
  expect(recalled.stamps).toEqual([stampAt()])
  const cleared = changedBy(recalled, 'history', '')
  expect(read(cleared, T0 + 300, pressed(TODAY))).toMatchObject({ act: 'none', note: { kind: 'seen' } })
})

test('arming accounts a stamped sentence standing in the box and spends its stamp', () => {
  const bridge = armed(disarmed, T0, pressed(TODAY), 'toolu_1')
  expect(bridge.stamps).toEqual([stampAt()])
  expect(read(changedBy(bridge, 'clear', ''), T0 + 300, pressed(TODAY))).toMatchObject({ act: 'none', note: { kind: 'seen' } })
})

test('a prompt that entered spends every stamp in it, the one a read found fresh with it, alone or inside a longer text', () => {
  const found = read(fresh(), T0 + 300, pressed(TODAY)).bridge
  for (const text of [pressed(TODAY), `my draft${pressed(TODAY)}`, `${pressed(TODAY)} please`]) {
    const entered = seenIn(found, text)
    expect(entered.fresh, text).toBeNull()
    expect(entered.stamps, text).toEqual([stampAt()])
    expect(read(entered, T0 + 600, pressed(TODAY)).act, text).toBe('none')
  }
  // A prompt with no stamp spends nothing.
  for (const text of [TODAY, 'hello']) expect(seenIn(found, text)).toBe(found)
})

test('the stamps other sessions kept are read by their shape and joined, and a tail of at most two hundred is kept', () => {
  expect(STAMPS_KEPT).toBe(200)
  expect(STAMP_STORE_KEY).toBe('bridge.stamps')
  const joined = recalled(fresh(), ['0000abcd', 'NOTASTMP', 7, '0000abcd', '0000abce', 'x'.repeat(8)])
  expect(joined.stamps).toEqual(['0000abcd', '0000abce', 'xxxxxxxx'])
  for (const stored of [undefined, null, 'a', { stamps: [] }, 7]) expect(recalled(fresh(), stored).stamps).toEqual([])
  expect(read(joined, T0 + 300, `${TODAY} ~0000abce`)).toMatchObject({ act: 'none', note: { kind: 'seen' } })
  const many = Array.from({ length: 250 }, (_, at) => stampAt(T0 + at))
  const kept = tailOf(many.slice(0, 120), many.slice(100))
  expect(kept).toEqual(many.slice(50))
  expect(tailOf('not a list', ['0000abcd'])).toEqual(['0000abcd'])
  // Those of other sessions stand before this session's own, and the newest two hundred are kept.
  expect(recalled({ ...fresh(), stamps: many.slice(100) }, many.slice(0, 120)).stamps).toEqual(many.slice(50))
})

test('the stamps of presses are kept apart from every stamp seen: only theirs go to the store, and none is ever sent again', () => {
  const token = 'cd ~username then'
  const both = `${token} and ${P}`
  // Every stamp a text holds is seen; only one right after a closed sentence is a press's.
  const seen = changedBy(fresh(), 'edit', both)
  expect(seen.stamps).toEqual(['username', stampAt()])
  expect(seen.presses).toEqual([stampAt()])
  expect(armed(disarmed, T0, both, 'toolu_1')).toMatchObject({ stamps: ['username', stampAt()], presses: [stampAt()] })
  expect(read(fresh(), T0 + 300, token).bridge).toMatchObject({ stamps: ['username'], presses: [] })
  // A press a read finds is a press's, and so is the stamp of a stamped whisper's words: no line of the table.
  expect(read(fresh(), T0 + 300, P).bridge.presses).toEqual([stampAt()])
  expect(changedBy(fresh(), 'edit', `${LIST} ~${stampAt()}`).presses).toEqual([])
  // Two hundred tokens of the person's push a press's stamp off the list of every stamp seen, never off the presses': the
  // same press put back into the box is still a stamp seen before.
  const found = read(fresh(), T0 + 300, P).bridge
  const flood = changedBy(found, 'edit', Array.from({ length: STAMPS_KEPT }, (_, at) => ` ~${stampAt(T0 + 10_000 + at)}`).join(''))
  expect(flood.stamps).not.toContain(stampAt())
  expect(flood.presses).toEqual([stampAt()])
  expect(read(flood, T0 + 600, P)).toMatchObject({ act: 'none', note: { kind: 'seen', sentence: TODAY } })
})

test('every line of a stamp the bridge logs has the one prefix, a sentence by its form, never the stamp', () => {
  expect(logLine.bare(TODAY)).toBe('jason bridge: did not send refresh-today: it carries no press stamp.')
  expect(logLine.seen(TODAY)).toBe('jason bridge: did not send refresh-today: its press stamp was seen before.')
  expect(logLine.late(TODAY)).toBe('jason bridge: did not send refresh-today: its press stamp is more than a minute from this clock.')
  expect(logLine.unstamped(GO)).toBe(`jason bridge: took the press stamp off go-start ${CMP} as it entered.`)
  expect(logLine.storeDown).toBe('jason bridge: the plugin\'s own store did not answer; the press stamps seen are kept by this session alone.')
  for (const kind of ['bare', 'seen', 'late'] as const) expect(noteLine({ kind, sentence: TODAY })).toBe(logLine[kind](TODAY))
})

test('a Start card\'s call accounts the box anew: a Go that waited from before it is never sent by the Go it allows', () => {
  const busy = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes, null, WHISPER, false)
  const proposed = armed(disarmed, T0, '', 'toolu_1', CREATE)
  const box = pressed(CREATE, T0 + 100)
  const waiting = busy(busy(proposed, T0 + 300, box).bridge, T0 + 600, box).bridge
  expect(waiting.pending).toMatchObject({ text: box, waiting: true })
  // A later Start card allows the same words; what waits in the box was pressed before it.
  const again = armed(waiting, T0 + 900, box, 'toolu_2', CREATE)
  expect(again.pending).toBeNull()
  expect(again.seen).toBe(box)
  expect(again.fresh).toBeNull()
  expect(twice(again, T0 + 1_200, box).act).toBe('none')
  // A fresh press after it is sent.
  expect(twice(again, T0 + 1_200, pressed(CREATE, T0 + 1_000))).toMatchObject({ act: 'send', sentence: CREATE })
  // Another card's call keeps what waits, as before: its sentence is still its own call's.
  const kept = armed(waiting, T0 + 900, box, 'toolu_2')
  expect(kept.pending).toEqual(waiting.pending)
})

test('a whisper that lands while a sentence waits puts the sentence back unsent, spends its stamp and says so', () => {
  const busy = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes, null, WHISPER, false)
  const waiting = busy(busy(fresh(), T0 + 300, P).bridge, T0 + 600, P).bridge
  expect(waiting.fresh).toBe(stampAt())
  for (const box of [LIST, `${P}\n${LIST}`]) {
    const tick = tickAt(waiting, T0 + 900, box, waiting.changes, P, true, false)
    expect(tick, box).toMatchObject({ act: 'whisper', restore: P, note: { kind: 'whispered', sentence: TODAY } })
    expect(tick.bridge.fresh).toBeNull()
    expect(tick.bridge.pending).toBeNull()
    // Put back, it is accounted for: the first idle read sends nothing.
    const back = emptied(tick.bridge, { isFilled: true, text: P })
    expect(twice(back, T0 + 1_200, P).act).toBe('none')
  }
  // A whisper over a draft that is no sentence notes nothing.
  expect('note' in tickAt(fresh(), T0 + 300, LIST, 0, 'half a thought', true)).toBe(false)
  expect(noteLine({ kind: 'whispered', sentence: TODAY })).toBe(
    'jason bridge: a whisper came while refresh-today waited; it is back in the box, unsent, for the person\'s Enter.',
  )
})

// A press with a draft in the box. The desktop app puts a press's sentence into the box at the caret, with nothing between:
// at the end of the person's draft, or inside it. A stamped sentence put so into the draft last accounted for, the draft
// around it exactly as it stood, is judged as a press alone in the box is, sent without its stamp, and the draft put back.

const DRAFT = 'мой черновик'
const AGENTS = 'Show the Agents card again.'

/** Armed at T0 with an empty box, and `draft` read in the box since. */
const withDraft = (draft: string = DRAFT): Bridge => read(fresh(), T0 + 100, draft).bridge

/** `draft` with `text` put into it at `at`, as the desktop app puts a fill at the caret: at its end where no place is named. */
const putInto = (draft: string, text: string, at: number = draft.length): string => draft.slice(0, at) + text + draft.slice(at)

/** One read at `now` of `box`, with no event during it, while the session is not idle. */
const whileBusy = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes, null, WHISPER, false)

test('a press at the end of a draft, nothing between them, is sent without its stamp, and the draft put back', () => {
  // The box as the desktop app left it, letter for letter, after a Refresh in the Agents card's header.
  const box = `${DRAFT}${pressed(AGENTS)}`
  const first = read(withDraft(), T0 + 300, box)
  expect(first).toEqual({
    act: 'none',
    bridge: { ...withDraft(), pending: { text: box, changes: 0 }, stamps: [stampAt()], presses: [stampAt()], fresh: stampAt() },
  })
  expect(read(first.bridge, T0 + 600, box)).toEqual({
    act: 'send',
    sentence: AGENTS,
    restore: DRAFT,
    into: true,
    at: DRAFT.length,
    back: `${DRAFT}${AGENTS}`,
    bridge: { ...first.bridge, seen: box, sentAt: T0 + 600, spent: 'toolu_1', pending: null, fresh: null },
  })
})

test('should the send not go, what is given back is the box as it stood, the stamp alone cut out of it', () => {
  for (const separator of ['', ' ', '\n\n', ' - ']) {
    const box = `Dear team${separator}${P}`
    expect(twice(withDraft('Dear team'), T0 + 300, box), box).toMatchObject({ act: 'send', into: true, back: `Dear team${separator}${TODAY}` })
  }
  for (let at = 0; at < DRAFT.length; at++)
    expect(twice(withDraft(), T0 + 300, putInto(DRAFT, P, at)), `@${at}`).toMatchObject({ act: 'send', back: putInto(DRAFT, TODAY, at) })
  // A press alone in the box, as before: the sentence is what is given back, and the tick names nothing more.
  const alone = twice(fresh(), T0 + 300, P)
  expect(alone.act).toBe('send')
  expect('into' in alone).toBe(false)
  expect('back' in alone).toBe(false)
})

test('what the bridge owes the box once a send came back: the draft named to put back where it entered, else the sentence', () => {
  const into = twice(withDraft('Dear team'), T0 + 300, `Dear team${P}`)
  const replaced = twice(withDraft('half a thought'), T0 + 300, P)
  const alone = twice(fresh(), T0 + 300, P)
  if (into.act !== 'send' || replaced.act !== 'send' || alone.act !== 'send') throw new Error('each of the three is sent')
  expect(owedAfter(into, true)).toEqual({ kind: 'draft', text: 'Dear team', into: true, cursor: 9 })
  expect(owedAfter(replaced, true)).toEqual({ kind: 'draft', text: 'half a thought', into: false })
  expect(owedAfter(alone, true)).toBeNull()
  // A send that did not go: the sentence in the draft it was put into, where it stood; else the sentence alone.
  expect(owedAfter(into, false)).toEqual({ kind: 'sentence', sentence: TODAY, text: `Dear team${TODAY}`, into: true, cursor: 9 + TODAY.length })
  expect(owedAfter(replaced, false)).toEqual({ kind: 'sentence', sentence: TODAY, text: TODAY, into: false })
  expect(owedAfter(alone, false)).toEqual({ kind: 'sentence', sentence: TODAY, text: TODAY, into: false })
  // Each is logged as the bridge's lines for a draft, or for a sentence, say it.
  const draft = { kind: 'draft', text: 'Dear team', into: true } as const
  const sentence = { kind: 'sentence', sentence: TODAY, text: TODAY, into: false } as const
  expect(owedLine(draft, 'back')).toBe(logLine.draft('back', true))
  expect(owedLine(draft, 'not empty')).toBe(logLine.draft('not empty', true))
  expect(owedLine(sentence, 'back')).toBe(logLine.givenBack(TODAY))
  expect(owedLine(sentence, 'disarmed')).toBe(logLine.notGivenBack(TODAY, 'disarmed'))
})

test('what is owed puts the caret back where the press stood: in the draft at its place, after the sentence given back', () => {
  for (let at = 0; at <= DRAFT.length; at++) {
    const tick = twice(withDraft(), T0 + 300, putInto(DRAFT, P, at))
    if (tick.act !== 'send') throw new Error(`a press at ${at} is sent`)
    expect(owedAfter(tick, true), `@${at}`).toEqual({ kind: 'draft', text: DRAFT, into: true, cursor: at })
    expect(owedAfter(tick, false), `@${at}`).toEqual({
      kind: 'sentence', sentence: TODAY, text: putInto(DRAFT, TODAY, at), into: true, cursor: at + TODAY.length,
    })
  }
  // After a separator at the draft's end: the draft goes back without it, the caret at its end.
  const after = twice(withDraft('Dear team'), T0 + 300, `Dear team\n\n${P}`)
  if (after.act !== 'send') throw new Error('a press after a separator is sent')
  expect(owedAfter(after, true)).toEqual({ kind: 'draft', text: 'Dear team', into: true, cursor: 9 })
  expect(owedAfter(after, false)).toEqual({
    kind: 'sentence', sentence: TODAY, text: `Dear team\n\n${TODAY}`, into: true, cursor: 11 + TODAY.length,
  })
  // A press that took the draft's place, or stood alone, names no caret: the box's own, at the end.
  const replaced = twice(withDraft('half a thought'), T0 + 300, P)
  if (replaced.act !== 'send') throw new Error('a press that replaced the draft is sent')
  expect('at' in replaced).toBe(false)
  expect('cursor' in (owedAfter(replaced, true) ?? {})).toBe(false)
  expect('cursor' in (owedAfter(replaced, false) ?? {})).toBe(false)
})

test('a press after a draft and a separator a host may put between them is sent, and the draft put back without it', () => {
  for (const separator of ['', ' ', '\n', '\n\n', '\r\n', ' - ']) {
    const tick = twice(withDraft('Dear team'), T0 + 300, `Dear team${separator}${P}`)
    expect(tick, JSON.stringify(separator)).toMatchObject({ act: 'send', sentence: TODAY, restore: 'Dear team', into: true })
  }
  // A separator with a letter or a digit in it, or one longer than four characters, makes no press put into the draft:
  // the box is left as it stands, and the stamp it holds is spent.
  for (const box of [`Dear team ok ${P}`, `Dear team 1 ${P}`, `Dear team      ${P}`]) {
    const tick = twice(withDraft('Dear team'), T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
    expect(tick.bridge.stamps, box).toEqual([stampAt()])
  }
})

test('a press put inside a draft, the draft around it exactly as it stood, is sent, and the draft put back', () => {
  for (let at = 0; at < DRAFT.length; at++) {
    const box = putInto(DRAFT, P, at)
    expect(twice(withDraft(), T0 + 300, box), box).toMatchObject({ act: 'send', sentence: TODAY, restore: DRAFT, into: true })
  }
  // Inside a draft nothing may stand between the press and the draft: the draft around it must be the draft exactly.
  for (const box of [putInto(DRAFT, ` ${P}`, 3), putInto(DRAFT, `${P} `, 4), putInto(DRAFT, `\n${P}`, 4), putInto(DRAFT, `${P}\n`, 0)]) {
    const tick = twice(withDraft(), T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
    expect(tick.bridge.stamps, box).toEqual([stampAt()])
  }
})

test('a press put into a draft that the bridge will not send is left in the box as it stands, its stamp spent, the log told', () => {
  const cases: readonly (readonly [Bridge, string, Note['kind']])[] = [
    [{ ...withDraft(), stamps: [stampAt()] }, P, 'seen'],
    [withDraft(), pressed(TODAY, T0 + 300 - stampWindowMs - 1), 'late'],
    [withDraft(), pressed(GO), 'go'],
    [{ ...withDraft(), spent: 'toolu_1' }, P, 'spent'],
    [stopped(withDraft()), P, 'stopped'],
  ]
  for (const [bridge, press, kind] of cases)
    for (const box of [putInto(DRAFT, press), putInto(DRAFT, press, 4)]) {
      const tick = read(bridge, T0 + 300, box)
      expect(tick, `${kind} ${box}`).toMatchObject({ act: 'none', note: { kind } })
      expect(tick.bridge.seen).toBe(box)
      expect(tick.bridge.fresh).toBeNull()
      expect(tick.bridge.stamps).toContain(press.slice(-8))
      const again = read(tick.bridge, T0 + 600, box)
      expect(again.act).toBe('none')
      expect('note' in again).toBe(false)
      // The person deletes the draft around it, with no event: the press left was seen, and is never sent.
      expect(twice(tick.bridge, T0 + 900, press).act).toBe('none')
    }
})

test('a bare sentence put into a draft is never sent: at its end it is noted with the separator, inside it left alone', () => {
  expect(read(withDraft(), T0 + 300, `${DRAFT}${TODAY}`)).toMatchObject({ act: 'none', note: { kind: 'appended', separator: '' } })
  for (let at = 0; at < DRAFT.length; at++) {
    const box = putInto(DRAFT, TODAY, at)
    const tick = twice(withDraft(), T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
  }
})

test('while the session is busy a press in a draft waits in the box as it stands; the first idle read sends it, the draft put back', () => {
  for (const box of [putInto(DRAFT, P), putInto(DRAFT, P, 4)]) {
    const first = whileBusy(withDraft(), T0 + 300, box)
    const second = whileBusy(first.bridge, T0 + 600, box)
    expect(second, box).toMatchObject({ act: 'none', note: { kind: 'waiting', sentence: TODAY } })
    expect(second.bridge.seen).toBe(DRAFT)
    expect(second.bridge.spent).toBeNull()
    const later = whileBusy(second.bridge, T0 + 90_000, box)
    expect(later.act).toBe('none')
    expect('note' in later).toBe(false)
    expect(read(later.bridge, T0 + 90_300, box)).toMatchObject({ act: 'send', sentence: TODAY, restore: DRAFT, into: true })
  }
})

test('a key while a press in a draft waits abandons it: never sent from there, its stamp spent', () => {
  const box = putInto(DRAFT, P)
  const waiting = whileBusy(whileBusy(withDraft(), T0 + 300, box).bridge, T0 + 600, box).bridge
  expect(waiting.pending).toMatchObject({ text: box, waiting: true })
  const typed = changedBy(waiting, 'edit', `${box}!`)
  expect(typed.pending).toBeNull()
  expect(typed.fresh).toBeNull()
  expect(typed.stamps).toEqual([stampAt()])
  expect(read(typed, T0 + 900, `${box}!`).act).toBe('none')
  // Taken back to the draft, and the same press read in it again: its stamp was seen.
  const back = changedBy(typed, 'edit', DRAFT)
  expect(read(back, T0 + 1_200, box)).toMatchObject({ act: 'none', note: { kind: 'seen', sentence: TODAY } })
})

test('a box that is not the draft with one press put into it, by one character, is not sent: left as it stands', () => {
  for (const other of ['мой чернови', 'мой черновиК', 'мой черновикк', 'Мой черновик', 'мой  черновик', 'мойчерновик'])
    for (const at of [0, 4, other.length]) {
      const box = putInto(other, P, at)
      const tick = twice(withDraft(), T0 + 300, box)
      expect(tick.act, box).toBe('none')
      expect(tick.bridge.seen, box).toBe(box)
      expect(tick.bridge.stamps, box).toEqual([stampAt()])
    }
})

test('two stamped sentences in a draft are not sent: the box is left as it stands, and both stamps are spent', () => {
  const other = pressed(MORE, T0 + 1)
  const both = [stampAt(), stampAt(T0 + 1)]
  for (const box of [`${DRAFT}${P}${other}`, `${DRAFT}${P} ${other}`, putInto(`${DRAFT}${other}`, P, 4), `${P}${DRAFT}${other}`, putInto(putInto(DRAFT, other, 8), P, 2)]) {
    const tick = twice(withDraft(), T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
    expect([...tick.bridge.stamps].sort(), box).toEqual(both)
  }
  // A draft that already holds a stamped sentence takes no other: a press put into it is left, its stamp spent.
  const holding = withDraft(`${DRAFT}${other}`)
  expect(holding.stamps).toEqual([stampAt(T0 + 1)])
  for (const box of [`${DRAFT}${other}${P}`, putInto(`${DRAFT}${other}`, P, 4)]) {
    const tick = twice(holding, T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
    expect([...tick.bridge.stamps].sort(), box).toEqual(both)
  }
  expect(read(holding, T0 + 300, `${DRAFT}${other}${P}`)).toMatchObject({ act: 'none', note: { kind: 'appended', separator: '' } })
})

test('a draft with a tilde and eight small letters or digits in it, no sentence before them, takes a press as any draft does', () => {
  for (const draft of ['cd ~username then', 'about ~12345678 rows', `${DRAFT} ~abcdefgh`, `${TODAY.slice(0, -1)} ~abcdefgh`])
    for (const at of [0, 4, draft.length]) {
      const box = putInto(draft, P, at)
      expect(twice(withDraft(draft), T0 + 300, box), box).toMatchObject({
        act: 'send', sentence: TODAY, restore: draft, into: true, back: putInto(draft, TODAY, at),
      })
    }
})

test('a press put inside the stamp of a press the draft holds is not sent, and the box is never changed', () => {
  const holding = `${DRAFT} ${pressed(MORE, T0 + 1)}`
  for (let at = holding.length - 9; at <= holding.length; at++) {
    const box = putInto(holding, P, at)
    const tick = twice(withDraft(holding), T0 + 300, box)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
  }
})

test('wherever a press lands in a draft that holds its words, the draft put back is that draft exactly, or the box is left as it stands', () => {
  const drafts = [
    `${TODAY} ${TODAY}`, `${TODAY}${TODAY}`, `Please: ${TODAY}`, TODAY.slice(0, -1), `${TODAY} ~`, `${TODAY} ~${stampAt().slice(0, 4)}`,
    'a ~ b', `${TODAY} and then`, `x${TODAY}`, `${DRAFT} ${pressed(MORE, T0 + 1)}`, `${TODAY} ~${stampAt()}x`,
  ]
  for (const draft of drafts)
    for (let at = 0; at <= draft.length; at++) {
      const box = putInto(draft, P, at)
      const tick = twice(withDraft(draft), T0 + 300, box)
      if (tick.act === 'send') {
        expect(tick.sentence, box).toBe(TODAY)
        expect(tick.restore, box).toBe(draft)
        expect(tick.back, box).toBe(putInto(draft, TODAY, at))
      } else {
        expect(tick.act, box).toBe('none')
        expect(tick.bridge.seen, box).toBe(box)
      }
    }
  // A draft that holds the sentence's words, but no stamp, takes the press at any place in it.
  for (const draft of [`${TODAY} ${TODAY}`, `${TODAY}${TODAY}`, `Please: ${TODAY}`, `${TODAY} and then`, `${TODAY} ~`])
    for (let at = 0; at <= draft.length; at++)
      expect(twice(withDraft(draft), T0 + 300, putInto(draft, P, at)), `${draft} @${at}`).toMatchObject({ act: 'send', sentence: TODAY, restore: draft })
})

test('every line of the sentence table begins with a capital and holds no tilde, which one reading of a press in a draft rests on', () => {
  // Two readings of a box as the draft with one press put into it would need a press read from the middle of another, or
  // a sentence that runs on into a stamp: neither can be while every line begins with a capital and can hold no tilde.
  for (const { name, pattern } of sentenceTable) {
    const source = pattern.source
    expect(pattern.flags, name).toBe('')
    expect(source, name).toMatch(/^\^[A-Z]/)
    // No tilde is written, nothing could stand for one (a wildcard, a negated class, an escape of a class or a code), and
    // no range of a class reaches it.
    expect(source, name).not.toMatch(/~|\[\^/)
    expect(source.replace(/\\[.*+?^${}()|[\]\\/-]/g, ''), name).not.toMatch(/\\|\./)
    for (const [, body] of source.matchAll(/\[([^\]]*)\]/g))
      for (const [, from, to] of (body ?? '').matchAll(/(.)-(.)/gu)) expect(from !== undefined && to !== undefined && from <= '~' && '~' <= to, `${name} [${body}]`).toBe(false)
  }
})

test('a press one read found, in a box changed around it since with no event, is the person\'s: never sent, the log told', () => {
  const box = putInto(DRAFT, P)
  const found = read(withDraft(), T0 + 300, box)
  // The draft deleted around the press, or the press moved inside it: edits the desktop app reports with no event.
  for (const changed of [P, putInto(DRAFT, P, 4), putInto(DRAFT, P, 0)]) {
    const tick = read(found.bridge, T0 + 600, changed)
    expect(tick, changed).toMatchObject({ act: 'none', note: { kind: 'moved', sentence: TODAY } })
    expect(tick.bridge.seen).toBe(changed)
    expect(tick.bridge.fresh).toBeNull()
    expect(twice(tick.bridge, T0 + 900, changed).act).toBe('none')
  }
  // A press found alone where a draft stood, and the draft then put back before it: the same.
  const alone = read(withDraft(), T0 + 300, P)
  expect(read(alone.bridge, T0 + 600, box)).toMatchObject({ act: 'none', note: { kind: 'moved', sentence: TODAY } })
  expect(logLine.moved(TODAY)).toBe('jason bridge: did not send refresh-today: the box changed around it before it was sent.')
  expect(noteLine({ kind: 'moved', sentence: TODAY })).toBe(logLine.moved(TODAY))
})

test('a press one read found, its stamp changed by hand or a second press put over it with no event, is never sent', () => {
  // The stamp's own characters changed to another stamp of its shape within the minute: the box changed around nothing
  // but the stamp, and that is an edit of the person's like any other.
  const other = pressed(TODAY, T0 + 1)
  const cases = [[fresh(), P, other], [withDraft(), putInto(DRAFT, P), putInto(DRAFT, other)], [withDraft(), putInto(DRAFT, P, 4), putInto(DRAFT, other, 4)]] as const
  for (const [bridge, box, changed] of cases) {
    const found = read(bridge, T0 + 300, box)
    const tick = read(found.bridge, T0 + 600, changed)
    expect(tick, changed).toMatchObject({ act: 'none', note: { kind: 'moved', sentence: TODAY } })
    expect(tick.bridge.stamps).toEqual([stampAt(), stampAt(T0 + 1)])
    expect(twice(tick.bridge, T0 + 900, changed).act).toBe('none')
  }
  // A second press over one that waits for the session, on a host whose fill replaces the box: neither is sent.
  const waiting = whileBusy(whileBusy(fresh(), T0 + 300, P).bridge, T0 + 600, P).bridge
  const second = pressed(MORE, T0 + 700)
  const tick = whileBusy(waiting, T0 + 900, second)
  expect(tick).toMatchObject({ act: 'none', note: { kind: 'moved', sentence: MORE } })
  expect(twice(tick.bridge, T0 + 1_200, second).act).toBe('none')
})

test('a stamp anywhere in a text the box was accounted for by is spent: at arming, by an event, by a read', () => {
  const inside = putInto(DRAFT, P, 4)
  expect(armed(disarmed, T0, inside, 'toolu_1').stamps).toEqual([stampAt()])
  expect(changedBy(fresh(), 'edit', `${inside}!`).stamps).toEqual([stampAt()])
  expect(read(fresh(), T0 + 300, `${inside}!`).bridge.stamps).toEqual([stampAt()])
  // Put back later into the draft it stood in, with no event: its stamp was seen.
  const cleared = changedBy(armed(disarmed, T0, inside, 'toolu_1'), 'clear', DRAFT)
  expect(read(cleared, T0 + 300, inside)).toMatchObject({ act: 'none', note: { kind: 'seen', sentence: TODAY } })
})

test('the draft a press was put into, put back after the send, is logged in a line of its own', () => {
  expect(logLine.draft('back', true)).toBe('jason bridge: put back the draft a card sentence was put into.')
  expect(logLine.draft('not empty', true)).toBe('jason bridge: did not put back the draft a card sentence was put into: the box was not empty.')
  expect(logLine.draft('prompt', true)).toBe('jason bridge: did not put back the draft a card sentence was put into: a prompt of the person\'s entered first.')
  expect(logLine.draft('disarmed', true)).toBe('jason bridge: did not put back the draft a card sentence was put into: the bridge was disarmed.')
  expect(logLine.draft('another', true)).toBe('jason bridge: did not put back the draft a card sentence was put into: the box was owed another after it.')
  expect(logLine.draft('back', false)).toBe(logLine.draft('back'))
  expect(logLine.givenBack(TODAY, true)).toBe('jason bridge: put refresh-today back into the empty box, in the draft it was put into.')
  expect(logLine.givenBack(TODAY, false)).toBe(logLine.givenBack(TODAY))
})

// A whisper with a draft in the box: put into the draft at the caret as a press is, it is taken out and the draft put back.

test('a whisper put inside the draft last read, the draft around it exactly as it stood, puts the draft back: never sent', () => {
  for (const [whisper, view] of [[REPORT, { kind: 'agent', id: CMP }], [LIST, { kind: 'list' }]] as const)
    for (let at = 0; at < 'my draft'.length; at++) {
      const box = putInto('my draft', whisper, at)
      const tick = tickAt(fresh(), T0 + 300, box, 0, 'my draft', true)
      expect(tick, box).toEqual({ act: 'whisper', how: 'inserted', restore: 'my draft', view, bridge: { ...fresh(), seen: box } })
    }
  // Inside a draft nothing may stand between the whisper and the draft, and the draft around it must be the draft exactly.
  for (const box of [
    putInto('my draft', ` ${LIST}`, 2), putInto('my draft', `${LIST} `, 3), putInto('my drafts', LIST, 3), putInto('My draft', LIST, 3),
    putInto(putInto('my draft', LIST, 3), REPORT, 2), putInto('my draft', `${LIST}${LIST}`, 3), putInto('my draft', `${LIST} more`, 3),
  ]) {
    const tick = tickAt(fresh(), T0 + 300, box, 0, 'my draft', true)
    expect(tick.act, box).toBe('none')
    expect(tick.bridge.seen, box).toBe(box)
  }
  // With the whisper switched off, a whisper inside a draft is the person's text like any other.
  expect(tickAt(fresh(), T0 + 300, putInto('my draft', LIST, 3), 0, 'my draft', false).act).toBe('none')
})

test('a whisper put inside a draft that holds its words is taken out: the draft put back is the draft exactly', () => {
  const draft = `a ${LIST} b`
  for (let at = 0; at < draft.length; at++) {
    const box = putInto(draft, LIST, at)
    expect(tickAt(fresh(), T0 + 300, box, 0, draft, true), box).toMatchObject({ act: 'whisper', restore: draft, view: { kind: 'list' } })
  }
})

test('a whisper put inside a draft that holds a waiting press puts both back: the press is the person\'s, its stamp spent', () => {
  const box = putInto(DRAFT, P)
  const waiting = whileBusy(whileBusy(withDraft(), T0 + 300, box).bridge, T0 + 600, box).bridge
  expect(waiting.pending).toMatchObject({ text: box, waiting: true })
  const whispered = putInto(box, LIST, 4)
  const tick = tickAt(waiting, T0 + 900, whispered, waiting.changes, box, true, false)
  expect(tick).toMatchObject({
    act: 'whisper', how: 'inserted', restore: box, view: { kind: 'list' }, note: { kind: 'whispered', sentence: TODAY },
  })
  expect(tick.bridge.stamps).toEqual([stampAt()])
  expect(tick.bridge.fresh).toBeNull()
  expect(tick.bridge.pending).toBeNull()
  // Filled back, the press is never sent from there.
  const back = { ...tick.bridge, seen: box }
  expect(twice(back, T0 + 1_200, box).act).toBe('none')
})
