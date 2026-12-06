import { expect, test } from 'claude-code/testing'

import { followSent, isSentRow, NEW_AGENT_SENTENCE, REFRESH_SENTENCE, revealLine, rowsKept, rowWatch } from './agents-core'
import { logLine, rowWaitMs } from './bridge-core'

// The view following a press, in the core: which row is the message a press sent, and how one move to it ends. The
// engine's move is passed in, so every answer it may give is held here, which the test kit cannot answer for a
// transcript row.

const OURS = { kind: 'plugin', name: 'jason', asUser: true } as const
const sentRow = (text: string, origin: unknown = OURS) => ({ text, origin, isExpanded: true })
const never = new Promise<never>(() => {})
const soon = Promise.resolve()

test('a row is the strip\'s only where the plugin sent it with exactly one of the two sentences', () => {
  expect(isSentRow(sentRow(NEW_AGENT_SENTENCE))).toBe(true)
  expect(isSentRow(sentRow(REFRESH_SENTENCE, { kind: 'plugin', name: 'jason' }))).toBe(true)
  expect(isSentRow(sentRow(NEW_AGENT_SENTENCE, { kind: 'composer' }))).toBe(false)
  expect(isSentRow(sentRow(NEW_AGENT_SENTENCE, { kind: 'plugin', name: 'notes', asUser: true }))).toBe(false)
  expect(isSentRow(sentRow(`${REFRESH_SENTENCE} `))).toBe(false)
  expect(isSentRow(sentRow('Show the Agents card.'))).toBe(false)
  expect(isSentRow({ text: REFRESH_SENTENCE })).toBe(false)
  expect(isSentRow(null)).toBe(false)
})

test('a press finds the first row of its sentence drawn after it began, and only that one', async () => {
  const rows = rowWatch()
  rows.drawn('msg_before', sentRow(REFRESH_SENTENCE))
  const expected = rows.expect(REFRESH_SENTENCE)
  rows.drawn('msg_before', sentRow(REFRESH_SENTENCE))
  rows.drawn('msg_typed', sentRow(REFRESH_SENTENCE, { kind: 'composer' }))
  rows.drawn('msg_new', sentRow(NEW_AGENT_SENTENCE))
  rows.drawn('', sentRow(REFRESH_SENTENCE))
  rows.drawn(7, sentRow(REFRESH_SENTENCE))
  rows.drawn('msg_2', sentRow(REFRESH_SENTENCE))
  rows.drawn('msg_3', sentRow(REFRESH_SENTENCE))
  expect(await expected.found).toBe('msg_2')
})

test('a later press takes the wait over: the earlier one ends with no row', async () => {
  const rows = rowWatch()
  const first = rows.expect(NEW_AGENT_SENTENCE)
  const second = rows.expect(NEW_AGENT_SENTENCE)
  expect(await first.found).toBeNull()
  rows.drawn('msg_1', sentRow(NEW_AGENT_SENTENCE))
  expect(await second.found).toBe('msg_1')
})

test('a wait ended by its press finds nothing, and does not end a later press\'s wait', async () => {
  const rows = rowWatch()
  const first = rows.expect(NEW_AGENT_SENTENCE)
  first.done()
  expect(await first.found).toBeNull()
  const second = rows.expect(NEW_AGENT_SENTENCE)
  first.done()
  rows.drawn('msg_1', sentRow(NEW_AGENT_SENTENCE))
  expect(await second.found).toBe('msg_1')
})

test('the rows kept are bounded: past the bound the oldest are let go', async () => {
  const rows = rowWatch()
  for (let index = 0; index <= rowsKept; index++) rows.drawn(`msg_${index}`, sentRow(REFRESH_SENTENCE))
  const expected = rows.expect(REFRESH_SENTENCE)
  rows.drawn(`msg_${rowsKept}`, sentRow(REFRESH_SENTENCE))
  rows.drawn('msg_0', sentRow(REFRESH_SENTENCE))
  expect(await expected.found).toBe('msg_0')
})

test('a row found asks one move to its top, and a move the engine made is logged as followed', async () => {
  const asked: string[] = []
  const line = await followSent(Promise.resolve('msg_1'), never, async requestId => {
    asked.push(requestId)
    return {}
  })
  expect(asked).toEqual(['msg_1'])
  expect(line).toBe('jason agents: the view followed the message a press sent.')
})

test('no row before the time is up: nothing is moved, and the line says so', async () => {
  const asked: string[] = []
  const move = async (requestId: string) => { asked.push(requestId); return {} }
  expect(await followSent(never, soon, move)).toBe(revealLine.undrawn)
  expect(await followSent(Promise.resolve(null), never, move)).toBe(revealLine.undrawn)
  expect(await followSent(Promise.reject(new Error('gone')), never, move)).toBe(revealLine.undrawn)
  expect(await followSent(never, Promise.reject(new Error('aborted')), move)).toBe(revealLine.undrawn)
  expect(asked).toEqual([])
  expect(revealLine.undrawn).toBe('jason agents: the message a press sent was not drawn within two seconds; the view stays where it is.')
})

// Each refusal the engine may give, and the closed words a line says it in: the desktop app's own answer to a move of a
// transcript row among them.
const REFUSALS = [
  ['not person-initiated', 'not person-initiated'],
  ['the window moved meanwhile', 'the window moved meanwhile'],
  ['no-surface: not person-initiated', 'no surface'],
  ['transcript not scrollable here', 'transcript not scrollable here'],
  ['A hook kept the window: <script>alert(1)</script>', 'another reason'],
] as const

for (const [deny, kind] of REFUSALS) {
  test(`a move refused with "${deny}" is one line of fixed words: ${kind}`, async () => {
    const line = await followSent(Promise.resolve('msg_1'), never, async () => ({ deny }))
    expect(line).toBe(`jason agents: the view did not follow the message a press sent: ${kind}.`)
  })
}

test('an engine with no such call, and a move that throws, are each one line and never a rejection', async () => {
  const missing = await followSent(Promise.resolve('msg_1'), never, () => {
    throw new TypeError('$.ui.scroll is not a function')
  })
  expect(missing).toBe('jason agents: this Claude Code has no way to move the view; it stays where it is.')
  const thrown = await followSent(Promise.resolve('msg_1'), never, async () => {
    throw new Error('no implementation for ui.scroll')
  })
  expect(thrown).toBe('jason agents: moving the view to the message a press sent failed; it stays where it is.')
  expect(await followSent(Promise.resolve('msg_1'), never, async () => null)).toBe(revealLine.followed)
})

// The composer bridge's send of a card's sentence ends as the strip's press does: one watch of the rows for both, the
// same chain to one move, and lines of the bridge's own, led as every line of the bridge is. Its wait is bounded by a
// constant of its own.

const CMP = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAV'
const TODAY = 'Show the Today card again.'
const GO = `Go: start the agent ${CMP}.`
const OPEN = 'Show the approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV in the Needs you card.'
const BRIDGE = logLine.view

/** The row's id where the watch found one by now, or `none`: a wait that never ends is never awaited. */
const foundNow = (found: Promise<string | null>): Promise<string | null> => Promise.race([found, soon.then(() => 'none')])

test('a row is the composer bridge\'s too where the plugin sent it with exactly one of the cards\' closed sentences', () => {
  for (const sentence of [TODAY, GO, OPEN]) {
    expect(isSentRow(sentRow(sentence))).toBe(true)
    expect(isSentRow(sentRow(sentence, { kind: 'composer' }))).toBe(false)
    expect(isSentRow(sentRow(sentence, { kind: 'plugin', name: 'notes', asUser: true }))).toBe(false)
    expect(isSentRow(sentRow(`${sentence} ~0000abcd`))).toBe(false)
  }
  // A whisper is never sent, so no row of one is ever the bridge's.
  expect(isSentRow(sentRow('The card shows the list of agents.'))).toBe(false)
})

test('one watch for both: a send of the bridge finds the first row of its sentence drawn after it began, and only that one', async () => {
  const rows = rowWatch()
  rows.drawn('msg_before', sentRow(TODAY))
  const expected = rows.expect(TODAY)
  rows.drawn('msg_before', sentRow(TODAY))
  rows.drawn('msg_typed', sentRow(TODAY, { kind: 'composer' }))
  rows.drawn('msg_refresh', sentRow(REFRESH_SENTENCE))
  rows.drawn('msg_go', sentRow(GO))
  rows.drawn('msg_2', sentRow(TODAY))
  rows.drawn('msg_3', sentRow(TODAY))
  expect(await foundNow(expected.found)).toBe('msg_2')
})

test('a send of the bridge and a press of the strip take the one wait over from each other: the earlier ends with no row', async () => {
  const rows = rowWatch()
  const bridge = rows.expect(TODAY)
  const strip = rows.expect(REFRESH_SENTENCE)
  expect(await bridge.found).toBeNull()
  rows.drawn('msg_1', sentRow(REFRESH_SENTENCE))
  expect(await strip.found).toBe('msg_1')
  const later = rows.expect(OPEN)
  rows.drawn('msg_2', sentRow(OPEN))
  expect(await foundNow(later.found)).toBe('msg_2')
})

test('the bridge waits five seconds at most for the row of a message it sent, a constant of its own', () => {
  expect(rowWaitMs).toBe(5_000)
  expect(BRIDGE.undrawn).toBe('jason bridge: the message the bridge sent was not drawn within five seconds; the view stays where it is.')
})

test('the bridge\'s send: a row found asks one move to its top, and a move the engine made is its own line', async () => {
  const asked: string[] = []
  const line = await followSent(Promise.resolve('msg_1'), never, async requestId => {
    asked.push(requestId)
    return {}
  }, BRIDGE)
  expect(asked).toEqual(['msg_1'])
  expect(line).toBe('jason bridge: the view followed the message the bridge sent.')
})

test('the bridge\'s send: no row before the time is up moves nothing, and its line says so', async () => {
  const asked: string[] = []
  const move = async (requestId: string) => { asked.push(requestId); return {} }
  expect(await followSent(never, soon, move, BRIDGE)).toBe(BRIDGE.undrawn)
  expect(await followSent(Promise.resolve(null), never, move, BRIDGE)).toBe(BRIDGE.undrawn)
  expect(await followSent(Promise.reject(new Error('gone')), never, move, BRIDGE)).toBe(BRIDGE.undrawn)
  expect(await followSent(never, Promise.reject(new Error('aborted')), move, BRIDGE)).toBe(BRIDGE.undrawn)
  expect(asked).toEqual([])
})

for (const [deny, kind] of REFUSALS) {
  test(`the bridge's send: a move refused with "${deny}" is one line of the bridge's, in fixed words: ${kind}`, async () => {
    const line = await followSent(Promise.resolve('msg_1'), never, async () => ({ deny }), BRIDGE)
    expect(line).toBe(`jason bridge: the view did not follow the message the bridge sent: ${kind}.`)
  })
}

test('the bridge\'s send: an engine with no such call, and a move that throws, are each one line and never a rejection', async () => {
  const missing = await followSent(Promise.resolve('msg_1'), never, () => {
    throw new TypeError('$.ui.scroll is not a function')
  }, BRIDGE)
  expect(missing).toBe('jason bridge: this Claude Code has no way to move the view; it stays where it is.')
  const thrown = await followSent(Promise.resolve('msg_1'), never, async () => {
    throw new Error('no implementation for ui.scroll')
  }, BRIDGE)
  expect(thrown).toBe('jason bridge: moving the view to the message the bridge sent failed; it stays where it is.')
  expect(await followSent(Promise.resolve('msg_1'), never, async () => null, BRIDGE)).toBe(BRIDGE.followed)
})
