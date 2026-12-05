import { expect, test } from 'claude-code/testing'

import { followSent, isSentRow, NEW_AGENT_SENTENCE, REFRESH_SENTENCE, revealLine, rowsKept, rowWatch } from './agents-core'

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

for (const [deny, kind] of [
  ['not person-initiated', 'not person-initiated'],
  ['the window moved meanwhile', 'the window moved meanwhile'],
  ['no-surface: not person-initiated', 'no surface'],
  ['A hook kept the window: <script>alert(1)</script>', 'another reason'],
] as const) {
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
