import type { EngineInterface, On, Timer } from 'claude-code'

import {
  answered, armed, blank, CARD_TOOLS, changedBy, contextFor, disarmed, emptied, forgotten, FRESH_CARD_TOOLS, goOf, isArmedAt,
  mayTickAt, START_TOOL,
  pollMs, putBack, readBox, spliced, stopped, tickAt, told, viewed, wasSent, WHISPER_LINES,
} from './bridge-core'
import type { Bridge, Memory } from './bridge-core'
import { inert } from './connect'
import { isDecidingSurface, momentOf } from './decide-core'

// The composer bridge. A card's page cannot send a message: each of its buttons that steers the conversation puts one
// of Jason's closed sentences into the message box, for the person to send. In Claude Code's desktop app, for ten
// minutes after one of the cards' tools ran in the session, the bridge reads the box three times a second; where a fill
// nothing the person did explains left the box reading exactly one of those sentences, it empties the box and sends
// that sentence as the person's own message, one sentence for each card's call; a Go only after a Start card, the one
// its call allows. Everything else in the box is left alone. The person's Stop and the session's end disarm it at once; no timer runs while it is disarmed. A whisper the card's page said into the box, the view the Agents card
// moved to, is taken out and never sent; the view is kept, and the person's next prompt carries it to the model.

type Engine = Pick<EngineInterface, 'env' | 'session' | 'clock' | 'prompt' | 'ui'>

/**
 * One bridge per load of the module: what it accounts the box for, its timer, when the read under way began, and what
 * it keeps of the box's last read and the card's view.
 */
type Held = { bridge: Bridge; timer: Timer | null; reading: number; memory: Memory }

function stop(held: Held): void {
  held.timer?.cancel()
  held.timer = null
}

/**
 * A sentence taken out of the box and not sent is put back, but only into a box still empty: never over what the person
 * typed since. It is accounted for before the fill, so no read made while the fill lands finds it fresh.
 */
async function giveBack($: Engine, held: Held, sentence: string): Promise<void> {
  const box = await $.prompt.read().catch(() => null)
  if (box === null || box.text !== '') return
  held.bridge = putBack(held.bridge, sentence)
  await $.prompt.fill({ text: sentence }).catch(() => null)
}

/** A send that failed puts the sentence back. */
async function send($: Engine, held: Held, sentence: string): Promise<void> {
  const sent = await $.prompt.submit({ text: sentence, asUser: true }).catch(() => null)
  if (wasSent(sent)) return
  await giveBack($, held, sentence)
}

/** One read of the box, while armed. */
async function tick($: Engine, held: Held): Promise<void> {
  const now = momentOf(await $.clock.now().catch(() => null))
  if (now === null || !mayTickAt(held.reading, now)) return
  held.reading = now
  try {
    const changes = held.bridge.changes
    const box = await $.prompt.read()
    const step = tickAt(held.bridge, now, box.text, changes, held.memory.read)
    held.bridge = step.bridge
    if (step.act === 'disarm') {
      stop(held)
      return
    }
    // A read no event came during is the box's last text, which a whisper's fill is measured against.
    if (held.bridge.changes === changes) held.memory = readBox(held.memory, box.text)
    if (step.act === 'whisper') {
      await whisper($, held, step)
      return
    }
    if (step.act !== 'send') return
    // The box is emptied first, so a sentence is never both sent and left there for the person's Enter; only a box that
    // took the empty text is sent.
    const filled = await $.prompt.fill({ text: '' }).catch(() => null)
    held.bridge = emptied(held.bridge, filled)
    // A Stop or the session's end that came while the box was emptied disarmed the bridge: nothing is sent.
    if (filled === null || !filled.isFilled || held.bridge.armedAt === null) {
      // A refused fill may still have landed where no app answered (`unanswered`), and a hook's refusal carries no
      // cause at all, so whatever the cause the box is read again: one it emptied gets the sentence back, for the
      // person's Enter; one it did not still holds it. So does one emptied before a Stop.
      await giveBack($, held, step.sentence)
      return
    }
    void send($, held, step.sentence)
  } finally {
    held.reading = 0
  }
}

/**
 * A whisper in the box: the view is kept, and the box is filled with what it held before the whisper, empty or the
 * draft as it was, and never sent. Which case it was goes to the debug log as a fixed line.
 */
async function whisper($: Engine, held: Held, step: Extract<ReturnType<typeof tickAt>, { act: 'whisper' }>): Promise<void> {
  held.memory = viewed(held.memory, step.view)
  const filled = await $.prompt.fill({ text: step.restore }).catch(() => null)
  held.bridge = emptied(held.bridge, filled)
  if (filled === null || !filled.isFilled) {
    $.ui.log(WHISPER_LINES.refused, { to: 'debug' })
    return
  }
  held.memory = readBox(held.memory, filled.text)
  $.ui.log(WHISPER_LINES[step.how], { to: 'debug' })
}

/**
 * A card's tool ran, by the call `call`: armed for ten minutes from now with one sentence to send for it, on the desktop
 * app alone and never in one of Jason's own runs. Where it was not armed, what the box holds now is accounted for, so
 * only a fill made from now on is sent. A Start card's call names `go`, the Go it allows.
 */
async function arm($: Engine, held: Held, call: string, go: string | null | undefined): Promise<void> {
  if (await inert($)) return
  const surfaces = await $.session.surfaces()
  if (!surfaces.some(isDecidingSurface)) return
  const now = momentOf(await $.clock.now().catch(() => null))
  if (now === null) return
  const box = await $.prompt.read()
  held.bridge = armed(held.bridge, now, box.text, call, go)
  held.memory = readBox(held.memory, box.text)
  if (held.timer === null && isArmedAt(held.bridge, now)) held.timer = $.clock.every(pollMs, () => void tick($, held))
}

export const registerBridge = (on: On): void => {
  const held: Held = { bridge: disarmed, timer: null, reading: 0, memory: blank }

  // Each card's tool by its full name: the call itself is passed on untouched, and the bridge is armed once it ends,
  // where the tool answered; a call that ended in an error or a refusal drew no card and arms nothing. A Start card's
  // call allows the Go its arguments name: the start of the agent its campaign_id names, or the proposal's create where
  // it names none. A fresh Agents card or Agent report shows its own first view: the view a whisper named before is
  // forgotten.
  for (const tool of CARD_TOOLS) {
    on('tool.call', { tool: tool as `mcp__${string}__${string}` }, async ($, e, next) => {
      const result = await next(e)
      if (FRESH_CARD_TOOLS.includes(tool)) held.memory = forgotten(held.memory)
      const go = tool === START_TOOL ? goOf((e as { readonly campaign_id?: unknown }).campaign_id) : undefined
      if (answered(result)) await arm($, held, e.tool_use_id, go).catch(() => undefined)
      return result
    })
  }

  // The person's own acts on the box, and every other change the engine reports: what they left is never sent. A key
  // is accounted before the edit settles, as the text the engine splices, so no read made meanwhile finds it fresh;
  // then as the box it settled into.
  on('prompt.edit', async ($, e, next) => {
    held.bridge = changedBy(held.bridge, 'edit', spliced(e))
    const after = await next(e)
    held.bridge = changedBy(held.bridge, 'edit', after.text)
    held.memory = readBox(held.memory, after.text)
    return after
  })
  on('prompt.change', async ($, e, next) => {
    held.bridge = changedBy(held.bridge, e.origin.kind, e.text)
    held.memory = readBox(held.memory, e.text)
    return next(e)
  })

  // The person's next prompt carries the view the last whisper named, once after it changed; the bridge's own sends,
  // a plugin's, never do.
  on('prompt.submit', async ($, e, next) => {
    const view = contextFor(held.memory, e.origin.kind, e.isMeta === true)
    if (view === null) return next(e)
    const entered = await next({ ...e, context: [...(e.context ?? []), view] })
    if (!('drop' in entered)) held.memory = told(held.memory)
    return entered
  })

  // The person's Stop disarms the bridge at once, before anything is awaited, and cancels its timer: a card's call
  // arms it anew.
  on('session.stop', ($, e, next) => {
    held.bridge = stopped(held.bridge)
    stop(held)
    return next(e)
  })

  // The session's end does too, after a /clear or a resume as well, where the process goes on; and a view never
  // outlives the session.
  on('session.end', async ($, e, next) => {
    held.bridge = stopped(held.bridge)
    stop(held)
    held.memory = forgotten(held.memory)
    return next(e)
  })
}
