import { atom, update } from 'claude-code'
import type { EngineInterface } from 'claude-code'

// The order in which the session's cards were asked for, shared by the strips that stand under the last one. Cards asked
// for at once may answer in any order, so a card's call takes its number as it begins, before its answer, and an answer
// never replaces what a later call left.

/** How many numbers were taken: one for each strip that hears a card's call. */
const counted = atom({ plugin: 'jason', key: 'cardCount' } as const, 0, { shape: 'card-count-1' })

/** The number of a card's call that begins now, higher than every one before it; 0 where none could be taken. */
export async function callNumber($: EngineInterface): Promise<number> {
  let seq = 0
  await update($, counted, held => (seq = held + 1)).catch(() => { seq = 0 })
  return seq
}
