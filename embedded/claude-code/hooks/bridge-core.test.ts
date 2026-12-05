import { expect, test } from 'claude-code/testing'

import {
  armed, armedForMs, CARD_TOOLS, changedBy, disarmed, emptied, isArmedAt, mayTickAt, pollMs, putBack, sendGapMs,
  tickAt, tickLimitMs, wasSent,
} from './bridge-core'
import type { Bridge } from './bridge-core'
import { NEW_AGENT_SENTENCE, REFRESH_SENTENCE } from './agents-core'
import { cardSentences, isCardSentence } from './sentences'

// The composer bridge's rules, with no engine: when a read of the box sends, and what it leaves accounted for.

const CMP = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAV'
const TODAY = 'Show the Today card again.'
const GO = `Go: start the agent ${CMP}.`
const T0 = 1_000_000

/** Armed at T0 with an empty box. */
const fresh = (): Bridge => armed(disarmed, T0, '')

/** One read at `now` of `box`, with no event during it. */
const read = (bridge: Bridge, now: number, box: string) => tickAt(bridge, now, box, bridge.changes)

test('the cards\' tools are the five of the cards\' server, by their full names', () => {
  expect(CARD_TOOLS).toEqual([
    'mcp__plugin_jason_jason__show_today',
    'mcp__plugin_jason_jason__show_agent',
    'mcp__plugin_jason_jason__show_agents',
    'mcp__plugin_jason_jason__show_needs',
    'mcp__plugin_jason_jason__show_start',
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

test('a fill of exactly one sentence, while armed, is sent once: the box is accounted for and the bridge armed anew', () => {
  const tick = read(fresh(), T0 + 300, TODAY)
  expect(tick).toEqual({ act: 'send', sentence: TODAY, bridge: { armedAt: T0 + 300, seen: TODAY, sentAt: T0 + 300, changes: 0 } })
  // The same text read again, the fill not taken back yet, sends nothing.
  expect(read(tick.bridge, T0 + 2_000, TODAY).act).toBe('none')
})

test('anything else in the box is left alone: a draft, a sentence inside a draft, a sentence with a space around it', () => {
  for (const box of ['hello', `Please. ${TODAY}`, `${TODAY} `, ` ${GO}`, `${TODAY}\n${TODAY}`, 'Go: start the agent cmp_1.']) {
    const tick = read(fresh(), T0 + 300, box)
    expect(tick.act).toBe('none')
    expect(tick.bridge.seen).toBe(box)
  }
})

test('a sentence standing in the box when the bridge was armed is never sent; one filled after it is', () => {
  const bridge = armed(disarmed, T0, TODAY)
  expect(read(bridge, T0 + 300, TODAY).act).toBe('none')
  expect(read(bridge, T0 + 300, GO)).toMatchObject({ act: 'send', sentence: GO })
})

test('armed again while armed, the box is not read anew, and the ten minutes run from the last call', () => {
  const once = read(fresh(), T0 + 300, 'draft').bridge
  const again = armed(once, T0 + 60_000, TODAY)
  expect(again.seen).toBe('draft')
  expect(again.armedAt).toBe(T0 + 60_000)
  expect(isArmedAt(again, T0 + 60_000 + armedForMs - 1)).toBe(true)
  expect(isArmedAt(again, T0 + 60_000 + armedForMs)).toBe(false)
})

test('ten minutes after the last call, or the last bridged send, a read disarms and sends nothing', () => {
  expect(read(fresh(), T0 + armedForMs - 1, TODAY).act).toBe('send')
  expect(read(fresh(), T0 + armedForMs, TODAY)).toEqual({ act: 'disarm', bridge: { ...fresh(), armedAt: null } })
  const sent = read(fresh(), T0 + 300_000, TODAY).bridge
  expect(read(sent, T0 + 300_000 + armedForMs - 1, GO).act).toBe('send')
  expect(read(sent, T0 + 300_000 + armedForMs, GO).act).toBe('disarm')
  // A clock read as earlier than the arming disarms too.
  expect(read(fresh(), T0 - 1, TODAY).act).toBe('disarm')
  expect(read(disarmed, T0, TODAY).act).toBe('disarm')
})

test('at most one bridged send a second: a fill inside it waits, unaccounted, and is sent by a later read', () => {
  const sent = emptied(read(fresh(), T0 + 300, TODAY).bridge, { isFilled: true, text: '' })
  const early = read(sent, T0 + 300 + sendGapMs - 1, GO)
  expect(early.act).toBe('none')
  expect(early.bridge.seen).toBe('')
  expect(read(early.bridge, T0 + 300 + sendGapMs, GO)).toMatchObject({ act: 'send', sentence: GO })
  // By a clock read as earlier than the last send, nothing is sent.
  expect(read(sent, T0 + 299, GO).act).not.toBe('send')
  expect(read({ ...sent, armedAt: T0 }, T0 + 299, GO).act).toBe('none')
})

test('a fill the box refused keeps the sentence accounted for: it is not sent from there', () => {
  const tick = read(fresh(), T0 + 300, TODAY)
  for (const refused of [{ isFilled: false, text: TODAY }, null]) {
    const after = emptied(tick.bridge, refused)
    expect(after.seen).toBe(TODAY)
    expect(read(after, T0 + 5_000, TODAY).act).toBe('none')
  }
  expect(emptied(tick.bridge, { isFilled: true, text: '' }).seen).toBe('')
})

test('a send that failed, filled back, is not sent again from there; a fresh fill after it is', () => {
  const tick = read(fresh(), T0 + 300, TODAY)
  const back = putBack(emptied(tick.bridge, { isFilled: true, text: '' }), TODAY)
  expect(read(back, T0 + 5_000, TODAY).act).toBe('none')
  expect(wasSent(null)).toBe(false)
  expect(wasSent({ drop: 'a Stop stands' })).toBe(false)
  expect(wasSent({})).toBe(true)
  expect(read(back, T0 + 5_000, GO).act).toBe('send')
})

test('a sentence recalled from history is not sent, nor after it is stepped through again', () => {
  const recalled = changedBy(fresh(), 'history', TODAY)
  expect(read(recalled, T0 + 300, TODAY).act).toBe('none')
  const back = changedBy(changedBy(recalled, 'history', ''), 'history', TODAY)
  expect(read(back, T0 + 600, TODAY).act).toBe('none')
})

test('a box the person changed by typing is not sent, even when it comes to read exactly a sentence', () => {
  let bridge = fresh()
  for (let at = 1; at <= TODAY.length; at++) bridge = changedBy(bridge, 'edit', TODAY.slice(0, at))
  expect(read(bridge, T0 + 300, TODAY).act).toBe('none')
  // A fill the page made, then a key and its deletion: what the person changed is theirs.
  const filled = read(fresh(), T0 + 300, 'x').bridge
  const typed = changedBy(changedBy(filled, 'edit', `${TODAY}x`), 'edit', TODAY)
  expect(read(typed, T0 + 600, TODAY).act).toBe('none')
})

test('every kind of change the engine reports is accounted for but an app\'s composer', () => {
  for (const kind of ['edit', 'history', 'clear', 'undo', 'plugin', 'engine', 'a kind not known yet']) {
    const after = changedBy(fresh(), kind, TODAY)
    expect(after.seen).toBe(TODAY)
    expect(after.changes).toBe(1)
    expect(read(after, T0 + 300, TODAY).act).toBe('none')
  }
  expect(changedBy(fresh(), 'app', TODAY)).toEqual(fresh())
})

test('a read during which an event came acts on nothing; the next read decides', () => {
  const bridge = fresh()
  const during = changedBy(bridge, 'clear', '')
  expect(tickAt(during, T0 + 300, TODAY, bridge.changes).act).toBe('none')
  expect(tickAt(during, T0 + 600, TODAY, during.changes).act).toBe('send')
})

test('nothing is sent twice for one fill: once sent, the same text needs a fill the bridge can see', () => {
  const sent = emptied(read(fresh(), T0 + 300, TODAY).bridge, { isFilled: true, text: '' })
  // The page fills the same sentence again: the box changed from empty, so it is a fresh fill, and sent.
  expect(read(sent, T0 + 5_000, TODAY).act).toBe('send')
  // A send whose emptying the bridge never saw: the box still reads the sentence, which is not sent again.
  expect(read(read(fresh(), T0 + 300, TODAY).bridge, T0 + 5_000, TODAY).act).toBe('none')
})

test('a read under way holds the next one, for a minute at most', () => {
  expect(mayTickAt(0, T0)).toBe(true)
  expect(mayTickAt(T0, T0)).toBe(false)
  expect(mayTickAt(T0, T0 + tickLimitMs - 1)).toBe(false)
  expect(mayTickAt(T0, T0 + tickLimitMs)).toBe(true)
  expect(mayTickAt(T0, T0 - 1)).toBe(true)
})
