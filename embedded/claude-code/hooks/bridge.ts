import type { EngineInterface, On, Timer } from 'claude-code'

import { followSent, maySendIn } from './agents-core'
import type { Expected, RowWatch } from './agents-core'
import {
  answered, armed, asOfIn, blank, CARD_TOOLS, carded, changedBy, contextFor, disarmed, disarmsAt, emptied, ended, eventKind, forgotten,
  FRESH_CARD_TOOLS, goOf, installOf, isArmedAt, isPersonsPrompt, logLine, mayTickAt, noteLine, owedAfter, owedLine, PLUGIN_TOOL, START_TOOL,
  pollMs, pressIn, putBack, readBox, recalled, rowWaitMs, seenIn, sends, spliced, stampSeen, stopped, tickAt, told, viewed, wasSent,
  WHISPER, WHISPER_LINES,
} from './bridge-core'
import type { Bridge, Memory, Owed, Tick, Unpaid } from './bridge-core'
import { keepStamps, readStamps, storeState } from './bridge-store'
import type { StoreState } from './bridge-store'
import { inert } from './connect'
import { isCardSentence, pressOf } from './sentences'
import { isDecidingSurface, momentOf } from './decide-core'

// The composer bridge. A card's page cannot send a message: each of its buttons that steers the conversation puts one
// of Jason's closed sentences into the message box, for the person to send. In Claude Code's desktop app, for ten
// minutes after one of the cards' tools ran in the session, the bridge reads the box three times a second; where a fill
// nothing the person did explains left the box reading exactly one of those sentences with the press stamp the page
// puts after it, a stamp it never saw before and made within a minute of the engine's clock, it empties the box and
// sends that sentence without the stamp as the person's own message, one sentence for each card's call; a sentence with
// no stamp is never sent, nor one whose stamp was seen before; a Go only after a Start card, the one its call allows.
// While the agent is working the sentence waits in the box, unsent, and the first read that finds the session idle
// sends it, so the bridge's sentence waits behind a turn only where one begins in that moment. A press with the
// person's draft in the box is sent the same way, where the fill replaced the draft or put the stamped sentence into
// it, at its end or inside it, the draft around it exactly as the bridge last read it: the draft is put back after the
// send, letter for letter, with the caret where the press stood, and a send that does not go gives the box back as it
// stood, the stamp alone cut out. Either goes back only into a box that stands empty, at once or at a later read while
// the bridge is armed, never while a prompt of the person's is on its way in, and the box is owed the latest alone; a
// box that holds anything else, a prompt of the person's once it entered and the disarm drop it, so a key typed in the
// moment between the send and its return costs the draft. Everything else in the box is left alone. The person's Stop
// ends sends at once; the session's end disarms it; no timer runs while it is disarmed. A whisper the card's page said
// into the box, alone or into the draft, the view the Agents card moved to, is taken out and never sent, after a Stop
// too, until the ten minutes are over; the view is kept, and the person's next prompt carries it to the model while the
// Agents card is fresh. Every prompt spends every stamp it holds; one that is exactly a stamped sentence, the person's
// own Enter on a press left alone in the box, enters without the stamp, and any other enters as it was written. The
// stamps seen are kept for the session, and, best effort, the newest stamps of presses in the plugin's own store for
// later sessions: only a stamp that stood right after one of the cards' closed sentences, never a text, nor a token of
// that shape standing anywhere else; a store that fails or never answers holds nothing up, and the session's memory and
// the minute still bound every send. Once a send of its own entered, the view follows the message it sent as it does
// after the agents strip's press, beside the bridge and never in its way: a wait of at most `rowWaitMs` for that
// message's row, through the one watch of the transcript's rows the strip shares, then one ask that Claude Code bring
// the row's top into view; nothing waits on it, so the reads, the sends and the draft owed go on as they did before.
// Each outcome is one fixed line of the debug log, led by `jason bridge:` (logLine in the core).

type Engine = Pick<EngineInterface, 'env' | 'session' | 'clock' | 'prompt' | 'ui' | 'store'>

/**
 * One bridge per load of the module: what it accounts the box for, its timer, when the read under way began, what it
 * keeps of the box's last read and the card's view, how many Stops and ends came, so a card's call that a Stop came
 * during arms nothing, how the plugin's own store has answered, what the box is owed, whether it is being put back, how
 * many of the person's prompts are on their way in, and the watch of the transcript's rows its sends are followed by.
 */
type Held = {
  bridge: Bridge
  timer: Timer | null
  reading: number
  memory: Memory
  stops: number
  store: StoreState
  owed: Owed | null
  repaying: boolean
  entering: number
  readonly rows: RowWatch
}

/** A read that sends: the sentence, and what goes back into the box after the send or in its place. */
type Sending = Extract<Tick, { act: 'send' }>

/** The stamps other sessions kept, joined to the session's own where the store gave them. */
function join(held: Held, stored: unknown): void {
  held.bridge = recalled(held.bridge, stored)
}

/**
 * The stamps of the presses seen are kept for later sessions, where one was added since the last write was tried, and no
 * other stamp: never awaited, so a store that never answers holds nothing up.
 */
function keep($: Engine, held: Held): void {
  void keepStamps($, held.store, line => log($, line), () => held.bridge.presses, stored => join(held, stored))
}

/** What the store holds is read, never awaited by a hook, and joined to the session's stamps when it answers. */
async function recall($: Engine, held: Held): Promise<void> {
  const read = await readStamps($, held.store, line => log($, line))
  if (read !== null) join(held, read.value)
}

/**
 * Where the box holds a press of a stamp this session never saw, alone or put into the person's draft, the store is read
 * first, for at most `storeWaitMs`, so a stamp another session saw since this one was armed is not made fresh; a store
 * that failed or did not answer in time is not waited on again until it answers.
 */
async function learn($: Engine, held: Held, text: string): Promise<void> {
  const press = pressIn(text, held.bridge.seen)
  if (press === null || held.store.down || held.bridge.fresh === press.stamp || stampSeen(held.bridge, press.stamp)) return
  await recall($, held)
}

function stop(held: Held): void {
  held.timer?.cancel()
  held.timer = null
}

/** What the box was owed is dropped unpaid, `why` said in one line of the log. */
function drop($: Engine, held: Held, why: Unpaid): void {
  const owed = held.owed
  if (owed === null) return
  held.owed = null
  log($, owedLine(owed, why))
}

/**
 * What the box is owed is put back, the caret where the press stood, but only into a box that stands empty: never over
 * what the person typed since. A read that finds the box holding anything else drops it; one that rejects, or a fill
 * the box refused, keeps it for the next read, and so does an event that came during the read. Nothing is filled while
 * a prompt of the person's is on its way in, which drops it once it entered. Only a fill's answer that the box took it,
 * or a read that finds the box holding it, pays it: the log says it was put back then alone, and where the box's answer
 * reads otherwise than what was given, one line more says so. It is accounted for before each fill, so no read made
 * while the fill lands finds it fresh.
 */
async function repay($: Engine, held: Held): Promise<void> {
  const owed = held.owed
  if (owed === null || held.repaying || held.entering > 0) return
  held.repaying = true
  try {
    const changes = held.bridge.changes
    const box = await $.prompt.read().catch(() => null)
    if (box === null || held.owed !== owed || held.bridge.changes !== changes || held.entering > 0) return
    if (box.text === owed.text) {
      held.memory = readBox(held.memory, box.text)
      held.owed = null
      held.bridge = putBack(held.bridge, owed.text)
      log($, owedLine(owed, 'back'))
      return
    }
    // Anything else in the box is left to the next read, which judges it as it judges any box: never kept as the box's
    // last text here, so a whisper the page said into the empty box is measured against the empty box, and taken out.
    if (box.text !== '') {
      drop($, held, 'not empty')
      return
    }
    held.memory = readBox(held.memory, box.text)
    const before = held.bridge.seen
    held.bridge = putBack(held.bridge, owed.text)
    const filled = await $.prompt.fill({ text: owed.text, ...(owed.cursor === undefined ? {} : { cursor: owed.cursor }) }).catch(() => null)
    if (filled === null || !filled.isFilled) {
      if (held.bridge.seen === owed.text) held.bridge = { ...held.bridge, seen: before }
      return
    }
    held.memory = readBox(held.memory, filled.text)
    if (held.owed !== owed) return
    held.owed = null
    log($, owedLine(owed, 'back'))
    if (filled.text !== owed.text) log($, logLine.otherwise)
  } finally {
    held.repaying = false
  }
}

/**
 * The box is owed what the bridge emptied it of, and it is put back now where the box stands empty; else at a later
 * read, while the bridge is armed. It is owed one thing at a time, the latest: what an earlier send left owed, and
 * still is, is dropped with its line. With no timer running the bridge was disarmed while the send was on its way:
 * what it leaves owed is dropped at once, never filled into the box; a disarm during the put-back drops it there.
 */
async function owe($: Engine, held: Held, owed: Owed): Promise<void> {
  drop($, held, 'another')
  held.owed = owed
  if (held.timer === null) {
    drop($, held, 'disarmed')
    return
  }
  await repay($, held)
}

/**
 * A send that entered leaves the box owed the draft its fill replaced or was put into, where there was one; one that
 * did not leaves it owed the sentence, in the draft it was put into, where it stood. One that entered has the view
 * follow the message it sent, beside it: what the box is owed is put back at once all the same.
 */
async function send($: Engine, held: Held, step: Sending): Promise<void> {
  const { sentence } = step
  // The wait for the row of the message this send makes, begun before the send, since the engine may draw the row before
  // the send answers; kept only where the sentence entered.
  const expected = held.rows.expect(sentence)
  const sent = await $.prompt.submit({ text: sentence, asUser: true }).catch(() => null)
  const entered = wasSent(sent)
  log($, entered ? logLine.sent(sentence) : logLine.notEntered(sentence))
  if (entered) void follow($, expected).catch(() => undefined)
  else expected.done()
  const owed = owedAfter(step, entered)
  if (owed !== null) await owe($, held, owed)
}

/**
 * After a send of the bridge's own entered, beside the bridge and never in its way: waits at most `rowWaitMs` for the row
 * of the message it sent, then asks the engine to bring that row's top into view, as the agents strip does after its
 * press. Nothing is sent and nothing waits on it. The host owns the transcript's scroll; an engine with no such call, a
 * row not drawn in time, a refusal and a throw all leave the view where it is, each with one debug line.
 */
async function follow($: Engine, expected: Expected): Promise<void> {
  const ended = typeof AbortController === 'function' ? new AbortController() : null
  try {
    const timeUp = $.clock.sleep(rowWaitMs, ended === null ? undefined : { signal: ended.signal })
    // The call is its own feature test: an engine that has none loads the module all the same and throws a TypeError
    // at the call, which `followSent` reads as no way to move the view.
    log($, await followSent(expected.found, timeUp, requestId => $.ui.scroll({ to: { requestId }, block: 'start' }), logLine.view))
  } catch {
    log($, logLine.view.failed)
  } finally {
    expected.done()
    ended?.abort()
  }
}

/** One line of the debug log, nothing on screen. */
function log($: Engine, line: string): void {
  $.ui.log(line, { to: 'debug' })
}

/**
 * Whether the session is idle, as the agents strip reads it: a state the engine did not say counts as idle; one it
 * could not read does not, so nothing is sent and the sentence stays for the person's Enter.
 */
async function idleNow($: Engine): Promise<boolean> {
  const info = await $.session.info().catch(() => null)
  return info !== null && maySendIn(info.state?.status)
}

/**
 * A read found the ten minutes over, or the session ended while it read: the bridge is disarmed, its timer cancelled,
 * the view forgotten and what the box is owed dropped. Only a bridge still armed when the read came back ran out its
 * ten minutes: one the session's end disarmed during the read was logged there.
 */
function disarm($: Engine, held: Held): void {
  const timedOut = held.bridge.armedAt !== null
  held.bridge = ended(held.bridge)
  stop(held)
  held.memory = forgotten(held.memory)
  if (timedOut) log($, logLine.disarmed('ten minutes'))
  drop($, held, 'disarmed')
}

/** One read of the box, while armed. */
async function tick($: Engine, held: Held): Promise<void> {
  const now = momentOf(await $.clock.now().catch(() => null))
  if (now === null || !mayTickAt(held.reading, now)) return
  held.reading = now
  try {
    // While the box is owed what the bridge emptied it of, a read puts that back and reads for nothing else: the box
    // stands empty, or the read drops the debt and the next read reads the box as it is.
    if (held.owed !== null && isArmedAt(held.bridge, now)) {
      await repay($, held)
      return
    }
    const changes = held.bridge.changes
    const armedAt = held.bridge.armedAt
    // Whether the session is idle matters only to a read that may send, which is one after a read that found a sentence;
    // it is read before the box, so an event during either read leaves this one acting on nothing.
    const idle = held.bridge.pending === null || (await idleNow($))
    const box = await $.prompt.read().catch(() => null)
    // A read that rejects found nothing to act on: it keeps nothing of the box and acts on nothing, but past the ten
    // minutes, which needs no box, it disarms the bridge as any read does.
    if (box === null) {
      if (held.bridge.armedAt === armedAt && disarmsAt(held.bridge, now)) disarm($, held)
      return
    }
    await learn($, held, box.text)
    // A card's call that armed the bridge during the read came after this read's moment: the read acts on nothing, so it
    // never disarms a bridge just armed. The next read decides.
    if (held.bridge.armedAt !== armedAt) return
    const step = tickAt(held.bridge, now, box.text, changes, held.memory.read, WHISPER, idle)
    if (step.act === 'disarm') {
      disarm($, held)
      return
    }
    held.bridge = step.bridge
    keep($, held)
    // A read no event came during is the box's last text, which a whisper's fill is measured against.
    if (held.bridge.changes === changes) held.memory = readBox(held.memory, box.text)
    if (step.act === 'whisper') {
      await whisper($, held, step)
      return
    }
    if (step.act === 'none') {
      if (step.note !== undefined) log($, noteLine(step.note))
      return
    }
    // The box is emptied first, so a sentence is never both sent and left there for the person's Enter; only a box that
    // took the empty text is sent.
    const filled = await $.prompt.fill({ text: '' }).catch(() => null)
    held.bridge = emptied(held.bridge, filled)
    if (filled !== null && filled.isFilled) held.memory = readBox(held.memory, filled.text)
    // A Stop or the session's end that came while the box was emptied ended sends: nothing is sent.
    if (filled === null || !filled.isFilled || !sends(held.bridge)) {
      // A refused fill may still have landed where no app answered (`unanswered`), and a hook's refusal carries no
      // cause at all, so whatever the cause the box is owed the sentence and read again: one it emptied gets the
      // sentence back, for the person's Enter; one it did not still holds it. So does one emptied before a Stop.
      if (filled === null || !filled.isFilled) log($, logLine.fillRefused(step.sentence))
      const owed = owedAfter(step, false)
      if (owed !== null) await owe($, held, owed)
      return
    }
    void send($, held, step)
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
    log($, WHISPER_LINES.refused)
    return
  }
  held.memory = readBox(held.memory, filled.text)
  log($, WHISPER_LINES[step.how])
  if (step.note !== undefined) log($, noteLine(step.note))
}

/**
 * The engine's clock read now, never throwing and never rejecting: null where it cannot be read. Its answer is awaited
 * later, so a clock slow to answer holds nothing back that need not wait on it.
 */
function momentSoon($: Engine): Promise<number | null> {
  try {
    return $.clock.now().then(momentOf, () => null)
  } catch {
    return Promise.resolve(null)
  }
}

/**
 * A card's tool ran, by the call `call`: armed for ten minutes from now with one sentence to send for it, on the desktop
 * app alone and never in one of Jason's own runs, and only where no Stop and no end came since the call began (`stops`,
 * the count then). Where it was not armed, what the box holds now is accounted for, so only a fill made from now on is
 * sent. A Start card's call names `go`, the Go it allows, and a Plugin card's `install`, whether its answer drew Install. An Agents card's or Agent report's call starts its view's ten
 * minutes where the page starts its own: at `asOf`, the moment its facts were read as the result says it; where the
 * result says none, at `began`, the moment the call began; the view is told no longer than the page whispers it.
 */
async function arm(
  $: Engine,
  held: Held,
  tool: string,
  call: string,
  go: string | null | undefined,
  install: boolean | undefined,
  stops: number,
  began: Promise<number | null>,
  asOf: number | null,
): Promise<void> {
  if (await inert($)) return
  const surfaces = await $.session.surfaces()
  if (!surfaces.some(isDecidingSurface)) return
  const now = momentOf(await $.clock.now().catch(() => null))
  if (now === null) return
  const from = asOf ?? (await began) ?? now
  const box = await $.prompt.read()
  if (held.stops !== stops) return
  // Armed on the session's memory at once; the stamps the store keeps for later sessions are joined when it answers.
  held.bridge = armed(held.bridge, now, box.text, call, go, install)
  void recall($, held)
  keep($, held)
  held.memory = readBox(held.memory, box.text)
  if (FRESH_CARD_TOOLS.includes(tool)) held.memory = carded(held.memory, from)
  if (held.timer === null && isArmedAt(held.bridge, now)) held.timer = $.clock.every(pollMs, () => void tick($, held))
  log($, logLine.armed(tool))
}

/**
 * A change an event reported left exactly a sentence in the box, stamped or not, while armed: it is not sent, and the
 * log says by what.
 */
function noteEvent($: Engine, held: Held, origin: { readonly kind: string; readonly name?: string }, text: string): void {
  const sentence = pressOf(text)?.sentence ?? (isCardSentence(text) ? text : null)
  if (!sends(held.bridge) || sentence === null) return
  const kind = eventKind(origin)
  if (kind !== null) log($, logLine.event(kind, sentence))
}

/** The bridge, its sends followed through `rows`, the one watch of the transcript's rows it shares with the agents strip. */
export const registerBridge = (on: On, rows: RowWatch): void => {
  const held: Held = {
    bridge: disarmed,
    timer: null,
    reading: 0,
    memory: blank,
    stops: 0,
    store: storeState(),
    owed: null,
    repaying: false,
    entering: 0,
    rows,
  }

  // Each card's tool by its full name: the call itself is passed on untouched, and the bridge is armed once it ends,
  // where the tool answered; a call that ended in an error or a refusal drew no card and arms nothing. A Start card's
  // call allows the Go its arguments name: the start of the agent its campaign_id names, or the proposal's create where
  // it names none. A Plugin card's call allows Install where its answer drew it, and takes it away where it drew none.
  // A fresh Agents card or Agent report shows its own first view: the view a whisper named before is
  // forgotten. A Stop that came while the call ran, or while it was armed, arms nothing.
  for (const tool of CARD_TOOLS) {
    on('tool.call', { tool: tool as `mcp__${string}__${string}` }, async ($, e, next) => {
      const stops = held.stops
      // The moment the call began is read beside the call, never before it: the card's call never waits on the clock.
      const began = momentSoon($)
      const result = await next(e)
      if (FRESH_CARD_TOOLS.includes(tool)) held.memory = forgotten(held.memory)
      const go = tool === START_TOOL ? goOf((e as { readonly campaign_id?: unknown }).campaign_id) : undefined
      const install = tool === PLUGIN_TOOL ? installOf(result.result) : undefined
      if (answered(result)) {
        await arm($, held, tool, e.tool_use_id, go, install, stops, began, asOfIn(result.result)).catch(() => undefined)
      }
      return result
    })
  }

  // The person's own acts on the box, and every other change the engine reports: what they left is never sent, and the
  // stamp of a press they left there is spent. A key is accounted before the edit settles, as the text the engine
  // splices, so no read made meanwhile finds it fresh; then as the box it settled into.
  on('prompt.edit', async ($, e, next) => {
    held.bridge = changedBy(held.bridge, 'edit', spliced(e))
    const after = await next(e)
    held.bridge = changedBy(held.bridge, 'edit', after.text)
    held.memory = readBox(held.memory, after.text)
    noteEvent($, held, { kind: 'edit' }, after.text)
    keep($, held)
    return after
  })
  on('prompt.change', async ($, e, next) => {
    held.bridge = changedBy(held.bridge, e.origin.kind, e.text)
    held.memory = readBox(held.memory, e.text)
    noteEvent($, held, e.origin, e.text)
    keep($, held)
    return next(e)
  })

  // Every stamp in every prompt that comes this way is spent, wherever it stands in it, so this session never sends a
  // recall of it: the person's own Enter on a draft with a press in it, a command's line, a prompt the host itself adds
  // (`isMeta`). A prompt that is exactly a stamped sentence, the person's own Enter on a press the bridge left in the
  // box, enters without its stamp, so neither the model nor the conversation reads one; any other prompt enters as it
  // was written, and a command's line and a prompt the host adds are never read as a press. The person's next prompt
  // carries the view the last whisper named, once after it changed, while the Agents card is fresh; the bridge's own
  // sends, a plugin's, never do. While a prompt of the person's is on its way in, nothing the box is owed is filled
  // back into it.
  on('prompt.submit', async ($, e, next) => {
    const persons = isPersonsPrompt(e.origin.kind, e.isMeta === true)
    if (persons) held.entering++
    try {
      held.bridge = seenIn(held.bridge, e.text)
      keep($, held)
      const press = e.command === undefined && e.isMeta !== true ? pressOf(e.text) : null
      if (press !== null) log($, logLine.unstamped(press.sentence))
      const input = press === null ? e : { ...e, text: press.sentence }
      const now = held.memory.view === null ? null : momentOf(await $.clock.now().catch(() => null))
      const view = contextFor(held.memory, input.origin.kind, input.isMeta === true, now)
      const entered = await next(view === null ? input : { ...input, context: [...(input.context ?? []), view] })
      if ('drop' in entered) return entered
      if (view !== null && held.memory.view !== null) {
        log($, logLine.told(held.memory.view))
        held.memory = told(held.memory)
      }
      // A prompt of the person's entered while the box was owed what the bridge emptied it of: the person moved on, and
      // nothing comes back after it.
      if (persons) drop($, held, 'prompt')
      return entered
    } finally {
      if (persons) held.entering--
    }
  })

  // The person's Stop ends sends at once, before anything is awaited: a card's call arms them anew. The timer runs on
  // for the rest of the ten minutes only to take a whisper out of the box, which a press on the card may still put there.
  on('session.stop', ($, e, next) => {
    held.stops++
    const was = sends(held.bridge)
    held.bridge = stopped(held.bridge)
    if (was) log($, logLine.stopped)
    return next(e)
  })

  // The session's end disarms the bridge at once and cancels its timer, after a /clear or a resume as well, where the
  // process goes on; and a view never outlives the session.
  on('session.end', async ($, e, next) => {
    held.stops++
    const was = held.bridge.armedAt !== null
    held.bridge = ended(held.bridge)
    stop(held)
    if (was) log($, logLine.disarmed('end'))
    drop($, held, 'disarmed')
    held.memory = forgotten(held.memory)
    return next(e)
  })
}
