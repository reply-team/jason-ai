import type { EngineInterface, On, Timer } from 'claude-code'

import {
  armed, CARD_TOOLS, changedBy, disarmed, emptied, isArmedAt, mayTickAt, pollMs, putBack, tickAt, wasSent,
} from './bridge-core'
import type { Bridge } from './bridge-core'
import { inert } from './connect'
import { isDecidingSurface, momentOf } from './decide-core'

// The composer bridge. A card's page cannot send a message: each of its buttons that steers the conversation puts one
// of Jason's closed sentences into the message box, for the person to send. In Claude Code's desktop app, for ten
// minutes after one of the cards' tools ran in the session or after the last sentence it sent, the bridge reads the box
// three times a second; where a fill nothing the person did explains left the box reading exactly one of those
// sentences, it empties the box and sends that sentence as the person's own message. Everything else in the box is
// left alone. No timer runs while it is disarmed.

type Engine = Pick<EngineInterface, 'env' | 'session' | 'clock' | 'prompt'>

/** One bridge per load of the module: what it accounts the box for, its timer, and when the read under way began. */
type Held = { bridge: Bridge; timer: Timer | null; reading: number }

function stop(held: Held): void {
  held.timer?.cancel()
  held.timer = null
}

/** A send that failed puts the sentence back, but only into a box still empty: never over what the person typed since. */
async function send($: Engine, held: Held, sentence: string): Promise<void> {
  const sent = await $.prompt.submit({ text: sentence, asUser: true }).catch(() => null)
  if (wasSent(sent)) return
  const box = await $.prompt.read()
  if (box.text !== '') return
  const back = await $.prompt.fill({ text: sentence }).catch(() => null)
  if (back !== null && back.isFilled) held.bridge = putBack(held.bridge, sentence)
}

/** One read of the box, while armed. */
async function tick($: Engine, held: Held): Promise<void> {
  const now = momentOf(await $.clock.now().catch(() => null))
  if (now === null || !mayTickAt(held.reading, now)) return
  held.reading = now
  try {
    const changes = held.bridge.changes
    const box = await $.prompt.read()
    const step = tickAt(held.bridge, now, box.text, changes)
    held.bridge = step.bridge
    if (step.act === 'disarm') {
      stop(held)
      return
    }
    if (step.act !== 'send') return
    // The box is emptied first, so a sentence is never both sent and left there for the person's Enter; only a box that
    // took the empty text is sent.
    const filled = await $.prompt.fill({ text: '' }).catch(() => null)
    held.bridge = emptied(held.bridge, filled)
    if (filled === null || !filled.isFilled) return
    void send($, held, step.sentence)
  } finally {
    held.reading = 0
  }
}

/**
 * A card's tool ran: armed for ten minutes from now, on the desktop app alone and never in one of Jason's own runs.
 * Where it was not armed, what the box holds now is accounted for, so only a fill made from now on is sent.
 */
async function arm($: Engine, held: Held): Promise<void> {
  if (await inert($)) return
  const surfaces = await $.session.surfaces()
  if (!surfaces.some(isDecidingSurface)) return
  const now = momentOf(await $.clock.now().catch(() => null))
  if (now === null) return
  const box = await $.prompt.read()
  held.bridge = armed(held.bridge, now, box.text)
  if (held.timer === null && isArmedAt(held.bridge, now)) held.timer = $.clock.every(pollMs, () => void tick($, held))
}

export const registerBridge = (on: On): void => {
  const held: Held = { bridge: disarmed, timer: null, reading: 0 }

  // Each card's tool by its full name: the call itself is passed on untouched, and the bridge is armed once it ends.
  for (const tool of CARD_TOOLS) {
    on('tool.call', { tool: tool as `mcp__${string}__${string}` }, async ($, e, next) => {
      const result = await next(e)
      await arm($, held).catch(() => undefined)
      return result
    })
  }

  // The person's own acts on the box, and every other change the engine reports: what they left is never sent.
  on('prompt.edit', async ($, e, next) => {
    const after = await next(e)
    held.bridge = changedBy(held.bridge, 'edit', after.text)
    return after
  })
  on('prompt.change', async ($, e, next) => {
    held.bridge = changedBy(held.bridge, e.origin.kind, e.text)
    return next(e)
  })
}
