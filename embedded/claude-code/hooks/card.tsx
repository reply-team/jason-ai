import { atom, memberOf, read, update } from 'claude-code'
import type { EngineInterface, On, UiPressArgument } from 'claude-code'

import type { JasonCardCall, JasonCardGo, JasonCardLast } from '../types'
import { revealSent } from './agents'
import { agentsWaitMs, isBusyAt, maySendIn, noPresses, NOT_SENT, pressAt, pressEnded, pressesFrom, REVEAL_SENT, STILL_WORKING } from './agents-core'
import type { Expected, RowWatch } from './agents-core'
import { answered, CARD_TOOLS } from './bridge-core'
import {
  actsOf, alsoHere, answerSentence, cardFrom, consentOf, GO_SENT, isGo, LATER_START, leavesSome, lineOf, notHere, NO_ACTS, NO_BUTTONS_HERE, NO_CALL, sentenceOfAct,
} from './card-core'
import type { CardAct, CardName } from './card-core'
import { callNumber } from './card-order'
import { inert } from './connect'
import { isDecidingSurface } from './decide-core'

// The card strip: a tool the model calls right after a card, and under its row the buttons of that card which send a
// sentence: Refresh, Needs you, Review, Go, More for a status, All plugins. A press sends one closed sentence as the person's own message, a turn
// of the agent as if they had typed it, and does nothing else: no program is started, no file is read or written, nothing
// is written in Jason. Go is sent once for a Start card's call, and only from under the last one. When a press may send is
// the agents strip's rule, and the view follows the message it sent as after the agents strip's.
//
// Claude Code's desktop app folds a run of two or more tool calls into one line, and a folded strip hides its buttons. So
// one card has one strip: where another strip belongs to the card (the account buttons under Start, the decisions under
// Needs you, New agent and Refresh under Agents, Install under one plugin), that strip draws this one's buttons in its own
// row too, as a group (`cardGroupDrawn`), by the same code and under the same one Go.

/** The name the plugin registers; the model sees the tool as `mcp__jason__card`. */
export const CARD = 'card'
export const CARD_TOOL = 'mcp__jason__card'

const calls = atom({ plugin: 'jason', key: 'cardCalls' } as const, null, { shape: 'card-call-2' })
const presses = atom({ plugin: 'jason', key: 'cardPresses' } as const, noPresses, { shape: 'card-presses-1' })
/** The buttons of the last card asked for, whichever it was, with its call's number; null before any card's call. */
const lastCard = atom({ plugin: 'jason', key: 'cardLast' } as const, null, { shape: 'card-last-3' })
/** The Go of the last Start card asked for: its call's number, and whether its Go was sent. */
const lastGo = atom({ plugin: 'jason', key: 'cardGo' } as const, { seq: 0, sent: false }, { shape: 'card-go-1' })

const DESCRIPTION = [
  'Call this right after one of Jason\'s cards whose words name it. It takes nothing and reads nothing but the last',
  'card\'s own call. In Claude Code\'s desktop app the person\'s own buttons for that card then stand right under it, such',
  'as Refresh or Review. A press sends one fixed sentence as the person\'s own message, which you answer as if they had',
  'typed it. Call it once for each card, before the next one is asked for: it draws the last card\'s buttons alone.',
  'The strip creates, starts, changes and runs nothing itself.',
  'Call it alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides the',
  'buttons. End with a short line of text to the person.',
].join(' ')

const INPUT_SCHEMA = { type: 'object', properties: {}, additionalProperties: false } as const

/** The tool as register.ts registers it at the session's start. */
export const cardTool = { name: CARD, description: DESCRIPTION, inputSchema: INPUT_SCHEMA, isDeferred: false } as const

/** Why auto mode's classifier need not be asked about the model's call of this tool: the reason beside the allow. */
export const CARD_JUDGED =
  'Jason\'s card strip starts nothing and runs nothing: it draws the person\'s own buttons under a card (Go, Needs you, Review, Refresh, More for a status, All plugins), each of which only sends a fixed sentence as the person\'s message.'

type Site = Parameters<EngineInterface['ui']['resolve']>[0] & { readonly requestId: string; readonly surface: string }

/** The moment of another strip's last press or act, by the engine's clock; 0 for none. */
type Moment = () => Promise<number>

/** A stored call's acts that make a sentence: one whose id or status is not of its shape gets no button and no words. */
const drawable = (call: JasonCardCall | null): readonly CardAct[] =>
  ((call?.acts ?? []) as readonly CardAct[]).filter(act => sentenceOfAct(act.name, act.value) !== null)

/** The buttons of one call, with the line over them, wherever they stand; `call` holds at least one that can be drawn. */
function drawActs($: EngineInterface, e: Site, rows: RowWatch, call: JasonCardCall, besides: Moment) {
  const { Box, Text, Button } = $.ui.resolve(e)
  const member = memberOf(calls, e)
  const acts = drawable(call)
  const say = (line: string | null): Promise<unknown> => update($, member, held => (held === null ? held : { ...held, line }))

  // A press, on the agents strip's rules: where it came from and inert read again; then the one rule of time, in one
  // guarded update; then the session's state; for a Go, the last Start card's one Go, taken in one guarded update. Only
  // then is the sentence sent, as the person's own words, in the press's own handler, so the turn it starts is theirs.
  const handler = (act: CardAct) => async (press: UiPressArgument): Promise<void> => {
    if (!isDecidingSurface(press.surface) || (await inert($))) return
    const sentence = sentenceOfAct(act.name, act.value)
    if (sentence === null) return
    const now = await $.clock.now().catch(() => null)
    if (typeof now !== 'number' || !Number.isFinite(now) || now < 0) return
    // Under another strip's buttons, a second's wait after any press there too: that press may have moved this row, and the
    // second click of a double click must not land on a button here.
    const beside = await besides()
    if (now >= beside && now - beside < agentsWaitMs) return
    let counts = false
    await update($, presses, stored => {
      const decided = pressAt(stored, now)
      counts = decided.acts
      return decided.presses
    })
    if (!counts) return
    let sentRow: Expected | null = null
    try {
      const { state } = await $.session.info()
      if (!maySendIn(state?.status)) {
        await say(STILL_WORKING)
        return
      }
      if (isGo(act.name)) {
        let refused: string | null = null
        await update($, lastGo, held => {
          refused = held.seq !== call.go ? LATER_START : held.sent ? GO_SENT : null
          return refused === null ? { ...held, sent: true } : held
        })
        if (refused !== null) {
          await say(refused)
          return
        }
      }
      await say(null)
      const expected = REVEAL_SENT ? rows.expect(sentence) : null
      const sent = await $.prompt.submit({ text: sentence, asUser: true, consent: consentOf(act.words) }).catch(() => null)
      if (sent === null || sent.drop !== undefined) {
        expected?.done()
        // A Go that did not enter was not sent: the card keeps it.
        if (isGo(act.name)) await update($, lastGo, held => (held.seq === call.go ? { ...held, sent: false } : held))
        await say(NOT_SENT)
      } else {
        sentRow = expected
      }
    } finally {
      const ended = await $.clock.now().catch(() => now)
      await update($, presses, stored => pressEnded(stored, typeof ended === 'number' && Number.isFinite(ended) ? ended : now))
    }
    // The press has ended; still in its own handler, the person's input, the view follows the message it sent.
    if (sentRow !== null) await revealSent($, sentRow)
  }

  // No hotkey, no autoFocus, no action and no role: only a click or the person's own Enter presses one, and a press backs
  // the turn it starts as the person's.
  return (
    <Box flexDirection="column" paddingX={1}>
      <Text dimColor>{lineOf(acts, call.rest)}</Text>
      {call.line === null ? null : <Text>{call.line}</Text>}
      <Box flexDirection="row" flexWrap="wrap" gap={1} rowGap={1}>
        {acts.map((act, at) => (
          <Button key={keyOf(act)} {...(at === 0 && acts.length > 1 ? { variant: 'primary' as const } : {})} onPress={handler(act)}>{act.words}</Button>
        ))}
      </Box>
    </Box>
  )
}

/** The last card's buttons, fixed for the call `requestId`: all of them, or none where the last card is not `card`. */
async function fix($: EngineInterface, requestId: string, card: CardName | null): Promise<readonly CardAct[]> {
  const last = await read($, lastCard)
  const own = last !== null && (card === null || last.card === card)
  const call: JasonCardCall = { acts: own ? last.acts : [], rest: own && last.rest, go: own ? last.go : 0, line: null }
  await update($, memberOf(calls, { requestId }), () => call)
  return drawable(call)
}

// The card's own buttons inside another strip's row, for the card that strip belongs to. Neither function ever throws:
// where this group cannot be read the other strip stands alone, and the other way round.

/** What a strip's model is told of the group: its words, whether it is drawn, and whether another card took its place. */
export type CardGroup = {
  readonly said: string
  readonly drawn: boolean
  readonly gone: boolean
  /** The agent of a Start card drawn for one, by its id as the card's call gave it and held to an id's shape; else null. */
  readonly campaign: string | null
}

/** Keeps the buttons of the last card, where it is `card`, at that strip's call `requestId`. */
export async function cardGroupFixed($: EngineInterface, requestId: string, card: CardName, desktop: boolean): Promise<CardGroup> {
  try {
    const last = await read($, lastCard)
    const acts = await fix($, requestId, card)
    const gone = desktop && last !== null && last.card !== card
    return { said: (gone ? notHere(card) : '') + alsoHere(acts, desktop), drawn: desktop && acts.length > 0, gone, campaign: acts.find(act => act.name === 'refresh-start-agent')?.value ?? null }
  } catch {
    return { said: '', drawn: false, gone: false, campaign: null }
  }
}

/**
 * Whether a press of a card's own button is under way, or was made or ended less than a second ago: no button of the strip
 * it stands in acts then, since that press may have moved the row. The one wait of the other direction is `besides`, in
 * `drawActs`. A clock that cannot be read holds nothing here: each strip's own rule reads it again.
 */
export async function cardGroupPressed($: EngineInterface): Promise<boolean> {
  const now = await $.clock.now().catch(() => null)
  if (typeof now !== 'number') return false
  const { began, last } = pressesFrom(await read($, presses))
  return isBusyAt(began, now) || (now >= last && now - last < agentsWaitMs)
}

/** Whether a Go was kept for the call `requestId`: its row then draws Go, which a slow read must not hold back. */
export async function cardGoStands($: EngineInterface, requestId: string): Promise<boolean> {
  return drawable(await read($, memberOf(calls, { requestId })).catch(() => null)).some(act => isGo(act.name))
}

/** The group to draw in that strip's row, or null where there is none; `besides` is the moment of that strip's last press. */
export async function cardGroupDrawn($: EngineInterface, e: Site, rows: RowWatch, besides: Moment) {
  try {
    const call = isDecidingSurface(e.surface) ? await read($, memberOf(calls, e)) : null
    return call === null || drawable(call).length === 0 ? null : drawActs($, e, rows, call, besides)
  } catch {
    return null
  }
}

/** The strip, its presses waiting for their rows in `rows`, the one watch it shares with the other strips and the bridge. */
export const registerCard = (on: On, rows: RowWatch): void => {
  // Auto mode's question about the model's call, answered in its classifier's place (README, "Auto mode"), on the agents
  // strip's terms: the run below never reads its input, starts no program and reads no file.
  on('tool.judge', { tool: CARD_TOOL }, async ($, e, next) =>
    e.ceiling !== undefined || e.isCeilingUnread === true || (await inert($)) ? next(e) : { decision: 'allow', reason: CARD_JUDGED })

  // Each card's call, passed through untouched: the buttons its strip draws are kept as the last card's. A call that ended
  // in an error or a refusal drew no card, so it leaves none; a Start card's call, answered or not, ends the Go before it.
  // Cards asked for at once may answer in any order, so each call takes its number before its answer, and an answer never
  // replaces what a later call left.
  for (const tool of CARD_TOOLS) {
    on('tool.call', { tool: tool as `mcp__${string}__${string}` }, async ($, e, next) => {
      const seq = await callNumber($)
      const result = await next(e)
      const card = cardFrom(tool)
      if (card === null || seq === 0) return result
      const acts = answered(result) ? actsOf(card, e as unknown as Readonly<Record<string, unknown>>, result.result) : []
      const rest = answered(result) && leavesSome(card, result.result)
      try {
        if (card === 'start') {
          await update($, lastGo, held => (held.seq > seq ? held : { seq, sent: false } satisfies JasonCardGo))
        }
        await update($, lastCard, held =>
          held !== null && held.seq > seq ? held : { card, acts, rest, go: card === 'start' ? seq : 0, seq } satisfies JasonCardLast)
      } catch {
        // The card is the server's answer and stands; its strip draws what was kept before, or nothing.
      }
      return result
    })
  }

  // The model's call: the last card's buttons are fixed with it, so its row draws those of the card it was called under.
  on('tool.run', { tool: CARD_TOOL }, async ($, e) => {
    if (await inert($)) return { deny: 'The card strip is not available in this session.' }
    const surfaces = await $.session.surfaces()
    return { result: answerSentence(surfaces.some(isDecidingSurface), await fix($, e.tool_use_id, null)) }
  }).catch(() => ({ deny: 'The card strip could not be drawn. The person says in words what they want next.' }))

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== CARD_TOOL) return next(e)
    const row = await next(e)
    if ((await inert($)) || e.props.isRunning) return row
    const { Box, Text } = $.ui.resolve(e)
    const call = await read($, memberOf(calls, e))
    const desktop = isDecidingSurface(e.surface)
    if (call === null || !desktop || drawable(call).length === 0) {
      const said = call === null ? NO_CALL : !desktop ? NO_BUTTONS_HERE : NO_ACTS
      return (
        <Box flexDirection="column">
          {row}
          <Box flexDirection="column" paddingX={1}>
            <Text dimColor>{said}</Text>
          </Box>
        </Box>
      )
    }
    return (
      <Box flexDirection="column">
        {row}
        {drawActs($, e, rows, call, async () => 0)}
      </Box>
    )
  })
}

/** A button's key: its sentence's name, with the status where a card has one button for each. */
export const keyOf = (act: CardAct): string => `card:${act.name}${act.name === 'agents-by-status' ? `:${act.value}` : ''}`
