import type { EngineInterface } from 'claude-code'

import { logLine, STAMP_STORE_KEY, STORE_TRIES, storeWaitMs, tailOf } from './bridge-core'

// The plugin's own store, where the bridge keeps the newest press stamps it saw for later sessions: best effort, never a
// gate. Every call on it is made inside a `try` in an async function, so an engine with no store (a `$.store` that is
// not there throws before any promise exists), a call that throws, one that rejects and one that never answers all come
// to the same: nothing read, nothing kept, sends going on by the session's memory and the minute, and one line of the
// debug log, once for the load of the module.

/** What the store's calls use: the store, which an engine may not have, and the clock that bounds a read. */
export type StoreEngine = Pick<EngineInterface, 'store' | 'clock'>

/** How the store has answered in this load of the module. */
export type StoreState = {
  /** The newest stamp a write was tried for: a write is tried again only for a stamp newer than it. */
  kept: string | null
  /** The store failed, or did not answer in time, since it last answered: a read of the box no longer waits on it. */
  down: boolean
  /** The one line that says the store did not answer was logged. */
  logged: boolean
}

export const storeState = (): StoreState => ({ kept: null, down: false, logged: false })

/** The store did not answer: said once, in one fixed line. `down` says a read of the box no longer waits on it. */
function failed(state: StoreState, log: (line: string) => void, down: boolean): void {
  if (down) state.down = true
  if (state.logged) return
  state.logged = true
  log(logLine.storeDown)
}

/** The end of the wait for a read, by the engine's clock; a clock that cannot wait ends it at once. */
async function waited($: StoreEngine): Promise<'late'> {
  try {
    await $.clock.sleep(storeWaitMs)
  } catch {
    // No wait: the read is let go now.
  }
  return 'late'
}

/** One read of the stamps the store holds; null where it threw, rejected or the engine has no store. */
async function readOnce($: StoreEngine, state: StoreState, log: (line: string) => void): Promise<{ readonly value: unknown } | null> {
  try {
    const value: unknown = await $.store.get(STAMP_STORE_KEY)
    state.down = false
    return { value }
  } catch {
    failed(state, log, true)
    return null
  }
}

/**
 * The stamps the store holds, read within `storeWaitMs`: null where the store failed, has none to give, or did not
 * answer by then, which counts as down until it answers again. Never throws.
 */
export async function readStamps($: StoreEngine, state: StoreState, log: (line: string) => void): Promise<{ readonly value: unknown } | null> {
  const read = readOnce($, state, log)
  const first = await Promise.race([read, waited($)])
  if (first !== 'late') return first
  failed(state, log, true)
  return null
}

/**
 * The stamps seen are kept for later sessions, where one was added since the last write was tried: what the store holds
 * and these, the newest `STAMPS_KEPT`, written only while the key stands at the version read, so a write another session
 * made in between is never lost; read and written again on the new version, at most `STORE_TRIES` times. What the store
 * held is joined to the session's stamps (`join`). A store that fails keeps nothing, is said once, and is tried again
 * only for a newer stamp; one that never answers holds nothing, since a newer stamp is written meanwhile. Never throws.
 */
export async function keepStamps(
  $: StoreEngine,
  state: StoreState,
  log: (line: string) => void,
  stamps: () => readonly string[],
  join: (stored: unknown) => void,
): Promise<void> {
  const newest = stamps().at(-1)
  if (newest === undefined || newest === state.kept) return
  state.kept = newest
  try {
    for (let tried = 0; tried < STORE_TRIES; tried++) {
      const read = await $.store.get(STAMP_STORE_KEY, { isVersioned: true })
      if (typeof read?.version !== 'number') break
      join(read.value)
      const written = await $.store.set(STAMP_STORE_KEY, tailOf(read.value, stamps()), { ifVersion: read.version })
      if (written?.isSet === true) {
        state.down = false
        return
      }
    }
    // Moved under every write, or answered in a shape it does not say: nothing kept, and the store is still read.
    failed(state, log, false)
  } catch {
    failed(state, log, true)
  }
}
