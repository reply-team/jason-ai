import { atom, memberOf, read, update } from 'claude-code'
import type { EngineInterface, On, UiPressArgument } from 'claude-code'

import type { JasonAgentsCall } from '../types'
import {
  actConsent, actSentence, actWords, answerSentence, LINE, maySendIn, NO_BUTTONS_HERE, NO_CALL, noPresses, NOT_SENT,
  followSent, pressAt, pressEnded, pressesFrom, REVEAL_SENT, revealLine, revealWaitMs, STILL_WORKING,
} from './agents-core'
import type { Act, Expected, RowWatch } from './agents-core'
import { closing } from './card-core'
import { cardGroupDrawn, cardGroupFixed, cardGroupPressed } from './card'
import { inert } from './connect'
import { isDecidingSurface } from './decide-core'

// The agents strip: a tool the model calls right after the Agents card, and under its row one line and the person's
// own two buttons, New agent and Refresh. A press sends one fixed sentence as the person's own message, a turn of the
// agent as if they had typed it, and does nothing else: no program is started, no file is read or written, nothing is
// written in Jason. The tool reads nothing and fixes only that the call was made.

/** The name the plugin registers; the model sees the tool as `mcp__jason__agents`. */
export const AGENTS = 'agents'
export const AGENTS_TOOL = 'mcp__jason__agents'

const calls = atom({ plugin: 'jason', key: 'agentsCalls' } as const, null, { shape: 'agents-call-1' })
const presses = atom({ plugin: 'jason', key: 'agentsPresses' } as const, noPresses, { shape: 'agents-presses-1' })

const DESCRIPTION = [
  'Call this right after show_agents drew the Agents card. It takes nothing and reads nothing. In Claude Code\'s desktop',
  'app the person\'s own buttons then stand right under the card: New agent and Refresh. A press sends one fixed',
  'sentence as the person\'s own message, which you answer as if they had typed it: New agent asks for a new agent to',
  'be set up with them, Refresh asks for the Agents card again. Where the card lists only part of a status, More for that',
  'status stands beside them. The strip creates, changes and runs nothing itself.',
  'Call it alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides the',
  'buttons. End with a short line of text to the person.',
].join(' ')

const INPUT_SCHEMA = { type: 'object', properties: {}, additionalProperties: false } as const

/** The tool as register.ts registers it at the session's start. */
export const agentsTool = { name: AGENTS, description: DESCRIPTION, inputSchema: INPUT_SCHEMA, isDeferred: false } as const

/** Why auto mode's classifier need not be asked about the model's call of this tool: the reason beside the allow. */
export const AGENTS_JUDGED =
  'Jason\'s agents strip reads nothing and runs nothing: it draws the person\'s own buttons under the Agents card, New agent, Refresh and More for a status, each of which only sends a fixed sentence as the person\'s message.'

/** One line of the engine's debug log, nothing on screen; a log that fails is let go. */
function log($: EngineInterface, line: string): void {
  try {
    $.ui.log(line, { to: 'debug' })
  } catch {
    // Nothing of the press depends on the line.
  }
}

/**
 * After a press's sentence has entered, from the press's own handler: waits a bounded time for the row of the message it
 * sent, then asks the engine to bring that row's top into view. The host owns the transcript's scroll; an engine with no
 * such call, a row not drawn in time, a refusal and a throw all leave the view where it is, each with one debug line.
 */
export async function revealSent($: EngineInterface, expected: Expected): Promise<void> {
  const ended = typeof AbortController === 'function' ? new AbortController() : null
  try {
    const timeUp = $.clock.sleep(revealWaitMs, ended === null ? undefined : { signal: ended.signal })
    // The call is its own feature test: an engine that has none loads the module all the same and throws a TypeError
    // at the call, which `followSent` reads as no way to move the view.
    log($, await followSent(expected.found, timeUp, requestId => $.ui.scroll({ to: { requestId }, block: 'start' })))
  } catch {
    log($, revealLine.failed)
  } finally {
    expected.done()
    ended?.abort()
  }
}

/**
 * The one hook of the transcript's rows, feeding `rows`, the one watch of the plugin's sentences for the strip's presses
 * and the composer bridge's sends alike. Every user-role row the transcript draws goes through it; it only notes the id
 * of a message this plugin sent with one of the cards' sentences, and passes the row on untouched. An engine that refuses
 * the hook leaves the strip and the bridge standing: their sends then find no row, and the view stays where it is.
 */
export function watchRows(on: On, rows: RowWatch): void {
  try {
    on('ui.render', { component: 'UserMessage' }, (_$, e, next) => {
      try {
        rows.drawn(e.requestId, e.props)
      } catch {
        // A row the watch cannot read is drawn as it is.
      }
      return next(e)
    })
  } catch {
    // No row is ever noted in this engine.
  }
}

/** The strip, its presses waiting for their rows in `rows`, the one watch it shares with the composer bridge. */
export const registerAgents = (on: On, rows: RowWatch): void => {
  // Auto mode's question about the model's call, answered in its classifier's place (README, "Auto mode"): the run
  // below never reads its input, starts no program and reads no file; it only records that the call was made. Never in
  // a person's place, never over an organization's ceiling or one that cannot be read, and never where the module
  // registers no tool. No `.catch`: a hook that fails is skipped, and the classifier decides.
  on('tool.judge', { tool: AGENTS_TOOL }, async ($, e, next) =>
    e.ceiling !== undefined || e.isCeilingUnread === true || (await inert($)) ? next(e) : { decision: 'allow', reason: AGENTS_JUDGED })

  // The model's call: nothing is read; the call is recorded, so its row may draw the buttons.
  on('tool.run', { tool: AGENTS_TOOL }, async ($, e) => {
    if (await inert($)) return { deny: 'The agents strip is not available in this session.' }
    const surfaces = await $.session.surfaces()
    const call: JasonAgentsCall = { line: null }
    await update($, memberOf(calls, { requestId: e.tool_use_id }), () => call)
    const desktop = surfaces.some(isDecidingSurface)
    const also = await cardGroupFixed($, e.tool_use_id, 'agents', desktop)
    return { result: answerSentence(desktop) + also.said + closing(desktop && !also.gone) }
  }).catch(() => ({ deny: 'The agents strip could not be drawn. The person asks in words for a new agent or for the Agents card again.' }))

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== AGENTS_TOOL) return next(e)
    const row = await next(e)
    if ((await inert($)) || e.props.isRunning) return row
    const { Box, Text, Button } = $.ui.resolve(e)
    const member = memberOf(calls, e)
    const call = await read($, member)
    const desktop = isDecidingSurface(e.surface)
    const said = call === null ? NO_CALL : desktop ? LINE : NO_BUTTONS_HERE
    if (call === null || !desktop) {
      return (
        <Box flexDirection="column">
          {row}
          <Box flexDirection="column" paddingX={1}>
            <Text dimColor>{said}</Text>
          </Box>
        </Box>
      )
    }

    const more = await cardGroupDrawn($, e, rows, async () => pressesFrom(await read($, presses)).last)
    // A press: where it came from and inert read again; then the strip's one rule of time, in one guarded update; then
    // the session's state, since a prompt sent while a turn runs would wait behind it. Only then is the sentence sent,
    // as the person's own words, in the press's own handler, so the turn it starts is theirs.
    const handler = (act: Act) => async (press: UiPressArgument): Promise<void> => {
      if (!isDecidingSurface(press.surface) || (await inert($))) return
      const now = await $.clock.now().catch(() => null)
      if (typeof now !== 'number' || !Number.isFinite(now) || now < 0) return
      // A press of the card's own button in this row may have moved it: for a second after one, nothing here acts.
      if (await cardGroupPressed($)) return
      let acts = false
      await update($, presses, stored => {
        const decided = pressAt(stored, now)
        acts = decided.acts
        return decided.presses
      })
      if (!acts) return
      // The wait for the row of the message this press sends, begun before the send, since the engine may draw the row
      // before the submit answers; kept only where the sentence entered.
      let sentRow: Expected | null = null
      try {
        const { state } = await $.session.info()
        if (!maySendIn(state?.status)) {
          await update($, member, held => (held === null ? held : { ...held, line: STILL_WORKING }))
          return
        }
        await update($, member, held => (held === null ? held : { ...held, line: null }))
        const expected = REVEAL_SENT ? rows.expect(actSentence[act]) : null
        const sent = await $.prompt.submit({ text: actSentence[act], asUser: true, consent: actConsent[act] }).catch(() => null)
        if (sent === null || sent.drop !== undefined) {
          expected?.done()
          await update($, member, held => (held === null ? held : { ...held, line: NOT_SENT }))
        } else {
          sentRow = expected
        }
      } finally {
        const ended = await $.clock.now().catch(() => now)
        await update($, presses, stored => pressEnded(stored, typeof ended === 'number' && Number.isFinite(ended) ? ended : now))
      }
      // The press has ended: its send, its second and its words stand. Only now, and still in its own handler, the
      // person's input, does the view follow to the row of the message it sent.
      if (sentRow !== null) await revealSent($, sentRow)
    }

    // No hotkey, no autoFocus, no action and no role on either button: only a click or the person's own Enter presses
    // it, and a press backs the turn it starts as the person's.
    return (
      <Box flexDirection="column">
        {row}
        <Box flexDirection="column" paddingX={1}>
          <Text dimColor>{LINE}</Text>
          {call.line === null ? null : <Text>{call.line}</Text>}
          <Box flexDirection="row" flexWrap="wrap" gap={1} rowGap={1}>
            <Button key="agents:new" variant="primary" onPress={handler('new')}>{actWords.new}</Button>
            <Button key="agents:refresh" onPress={handler('refresh')}>{actWords.refresh}</Button>
          </Box>
        </Box>
        {more}
      </Box>
    )
  })
}
