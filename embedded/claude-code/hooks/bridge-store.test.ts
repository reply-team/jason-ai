import { expect, test } from 'claude-code/testing'

import { logLine, STAMP_STORE_KEY, STORE_TRIES } from './bridge-core'
import { keepStamps, readStamps, storeState } from './bridge-store'
import type { StoreEngine } from './bridge-store'

// The plugin's own store, as the bridge uses it, with no engine: best effort. Whatever the store does, a call answers,
// throws, rejects, never answers or is not there at all, these never throw, never hold the bridge longer than a bound,
// and say so in one line of the debug log, once.

/** A `$` made of the parts given, as an engine with no such call would hand it over. */
const engineOf = (parts: Record<string, unknown>): StoreEngine => parts as unknown as StoreEngine

/** A clock whose wait never ends, so a read is bounded by nothing but the store. */
const stillClock = { sleep: (): Promise<void> => new Promise(() => undefined), now: async (): Promise<number> => 0 }

/** A clock whose wait ends at once: a read is let go where the store has not answered by the next turn of the loop. */
const quickClock = { sleep: async (): Promise<void> => undefined, now: async (): Promise<number> => 0 }

const logger = () => {
  const lines: string[] = []
  return { lines, log: (line: string): void => void lines.push(line) }
}

test('a read of a store that is not there, or throws before it answers, answers nothing and says so once', async () => {
  for (const store of [undefined, { get: (): never => { throw new TypeError('no store') } }, { get: (): Promise<never> => Promise.reject(new Error('locked')) }]) {
    const { lines, log } = logger()
    const state = storeState()
    const $ = engineOf(store === undefined ? { clock: stillClock } : { clock: stillClock, store })
    expect(await readStamps($, state, log)).toBeNull()
    expect(await readStamps($, state, log)).toBeNull()
    expect(state.down).toBe(true)
    expect(lines).toEqual([logLine.storeDown])
  }
})

test('a read the store never answers is let go when the wait ends: nothing, said once', async () => {
  const { lines, log } = logger()
  const state = storeState()
  const $ = engineOf({ clock: quickClock, store: { get: (): Promise<never> => new Promise(() => undefined) } })
  expect(await readStamps($, state, log)).toBeNull()
  expect(state.down).toBe(true)
  expect(lines).toEqual([logLine.storeDown])
})

test('a read the store answers gives what it holds, and a store that answers again is no longer down', async () => {
  const { lines, log } = logger()
  const state = { ...storeState(), down: true, logged: true }
  const $ = engineOf({ clock: stillClock, store: { get: async (key: string) => (key === STAMP_STORE_KEY ? ['0000abcd'] : null) } })
  expect(await readStamps($, state, log)).toEqual({ value: ['0000abcd'] })
  expect(state.down).toBe(false)
  expect(lines).toEqual([])
})

test('a write to a store that is not there or throws fails open, says so once, and is tried again only for a new stamp', async () => {
  for (const failing of ['absent', 'throws'] as const) {
    const { lines, log } = logger()
    const state = storeState()
    let calls = 0
    const store = { get: (): never => { calls++; throw new TypeError('locked') }, set: (): never => { throw new TypeError('locked') } }
    const $ = engineOf(failing === 'absent' ? { clock: stillClock } : { clock: stillClock, store })
    let stamps: readonly string[] = ['0000abcd']
    await keepStamps($, state, log, () => stamps, () => undefined)
    await keepStamps($, state, log, () => stamps, () => undefined)
    stamps = ['0000abcd', '0000abce']
    await keepStamps($, state, log, () => stamps, () => undefined)
    expect(lines, failing).toEqual([logLine.storeDown])
    if (failing === 'throws') expect(calls).toBe(2)
  }
})

test('a write the store never answers holds nothing: a new stamp is written meanwhile', async () => {
  const { lines, log } = logger()
  const state = storeState()
  let calls = 0
  const $ = engineOf({ clock: stillClock, store: { get: (): Promise<never> => { calls++; return new Promise(() => undefined) } } })
  let stamps: readonly string[] = ['0000abcd']
  void keepStamps($, state, log, () => stamps, () => undefined)
  stamps = ['0000abcd', '0000abce']
  void keepStamps($, state, log, () => stamps, () => undefined)
  await Promise.resolve()
  expect(calls).toBe(2)
  expect(lines).toEqual([])
})

test('a write made under a version another session moved is made again on the new one, a bounded number of times', async () => {
  const { lines, log } = logger()
  const state = storeState()
  // The store holds another session's stamp; every write misses, as if another session wrote each time in between.
  const writes: unknown[] = []
  const joined: unknown[] = []
  const $ = engineOf({
    clock: stillClock,
    store: {
      get: async () => ({ value: ['0000aaaa'], version: 7 }),
      set: async (_: string, value: unknown, options: { ifVersion: number }) => {
        writes.push({ value, ifVersion: options.ifVersion })
        return { isSet: false, version: 8 }
      },
    },
  })
  await keepStamps($, state, log, () => ['0000abcd'], value => void joined.push(value))
  expect(writes).toHaveLength(STORE_TRIES)
  expect(writes[0]).toEqual({ value: ['0000aaaa', '0000abcd'], ifVersion: 7 })
  expect(joined).toHaveLength(STORE_TRIES)
  expect(lines).toEqual([logLine.storeDown])
  // A write that lands is made once.
  const landed: unknown[] = []
  const answering = engineOf({
    clock: stillClock,
    store: {
      get: async () => ({ value: undefined, version: 0 }),
      set: async (_: string, value: unknown, options: { ifVersion: number }) => {
        landed.push({ value, ifVersion: options.ifVersion })
        return { isSet: true, version: 1 }
      },
    },
  })
  await keepStamps(answering, storeState(), log, () => ['0000abcd'], () => undefined)
  expect(landed).toEqual([{ value: ['0000abcd'], ifVersion: 0 }])
})
