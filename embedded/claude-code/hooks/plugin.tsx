import { atom, memberOf, read, update } from 'claude-code'
import type { On, UiPressArgument } from 'claude-code'

import type { JasonPluginCall, JasonPluginCard } from '../types'
import { revealSent } from './agents'
import { maySendIn, noPresses, NOT_SENT, pressAt, pressEnded, pressesFrom, REVEAL_SENT, STILL_WORKING } from './agents-core'
import type { Expected, RowWatch } from './agents-core'
import { answered } from './bridge-core'
import { closing } from './card-core'
import { cardGroupDrawn, cardGroupFixed, cardGroupPressed } from './card'
import { callNumber } from './card-order'
import { inert } from './connect'
import { isDecidingSurface } from './decide-core'
import {
  answerSentence, INSTALL_CONSENT, INSTALL_WORDS, installIdOf, installOf, installSentenceOf, LATER_CARD, LINE, NO_BUTTONS_HERE, NO_CALL,
  NO_INSTALL, PLUGIN_CARD_TOOL,
} from './plugin-core'

// The plugin strip: a tool the model calls right after the card of one plugin, and under its row one line and the
// person's own Install button, drawn only where that card offers Install. A press sends one sentence naming that card's
// plugin by its id as the person's own message, a turn of the agent as if they had typed it, and does nothing else: no program is started, no file is read
// or written, nothing is written in Jason. It installs nothing; the agent does, on that turn, under the skills' rules.
// When a press may send is the agents strip's rule, and the view follows the message it sent as after the agents strip's.

/** The name the plugin registers; the model sees the tool as `mcp__jason__plugin`. */
export const PLUGIN = 'plugin'
export const PLUGIN_TOOL = 'mcp__jason__plugin'

const calls = atom({ plugin: 'jason', key: 'pluginCalls' } as const, null, { shape: 'plugin-call-2' })
const presses = atom({ plugin: 'jason', key: 'pluginPresses' } as const, noPresses, { shape: 'plugin-presses-1' })
/**
 * What the last Plugin card asked for left: whether its answer offers Install, the id of the plugin whose Install a strip
 * may draw and send, and its call's number, taken before its answer whether it answered or not, which a strip keeps from
 * its own call to tell a later card from its own. Null before any call.
 */
const lastCard = atom({ plugin: 'jason', key: 'pluginCard' } as const, null, { shape: 'plugin-card-2' })

const DESCRIPTION = [
  'Call this right after show_plugin drew the card of one plugin, where that card\'s summary says to. It takes nothing',
  'and reads nothing. In Claude Code\'s desktop app the person\'s own Install button then stands right under the card,',
  'only where the card shows a ready plugin of Jason\'s own that is not placed here. A press sends one sentence as the',
  'person\'s own message, "Install the plugin <id>." with the id of the plugin that card shows, which you answer as the',
  'card\'s summary says. All plugins stands beside it. The strip installs, changes and runs nothing itself.',
  'Call it alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides the',
  'buttons. End with a short line of text to the person.',
].join(' ')

const INPUT_SCHEMA = { type: 'object', properties: {}, additionalProperties: false } as const

/** The tool as register.ts registers it at the session's start. */
export const pluginTool = { name: PLUGIN, description: DESCRIPTION, inputSchema: INPUT_SCHEMA, isDeferred: false } as const

/** Why auto mode's classifier need not be asked about the model's call of this tool: the reason beside the allow. */
export const PLUGIN_JUDGED =
  'Jason\'s plugin strip reads nothing, runs nothing and installs nothing: it draws the person\'s own buttons under the Plugin card, Install and All plugins, each of which only sends a fixed sentence as the person\'s message.'

/** The strip, its presses waiting for their rows in `rows`, the one watch it shares with the agents strip and the bridge. */
export const registerPlugin = (on: On, rows: RowWatch): void => {
  // Auto mode's question about the model's call, answered in its classifier's place (README, "Auto mode"), on the agents
  // strip's terms: the run below never reads its input, starts no program and reads no file.
  on('tool.judge', { tool: PLUGIN_TOOL }, async ($, e, next) =>
    e.ceiling !== undefined || e.isCeilingUnread === true || (await inert($)) ? next(e) : { decision: 'allow', reason: PLUGIN_JUDGED })

  // The Plugin card's call, passed through untouched: whether its answer offers Install, and the id of the plugin whose
  // Install a strip may send, are kept as the last Plugin card's, with its call's number. Of cards asked for at once the last
  // is the one asked for last, whichever answered last. A call that ended in an error or a refusal offers none, so a strip after it draws no Install, and
  // it counts as a later card too: a strip drawn before it no longer stands under the last card.
  on('tool.call', { tool: PLUGIN_CARD_TOOL as `mcp__${string}__${string}` }, async ($, e, next) => {
    const seq = await callNumber($)
    const result = await next(e)
    if (seq === 0) return result
    const install = answered(result) && installOf(result.result)
    const plugin = install ? installIdOf(result.result) : null
    await update($, lastCard, held => (held !== null && held.seq > seq ? held : { install, plugin, seq } satisfies JasonPluginCard)).catch(() => undefined)
    return result
  })

  // The model's call: nothing is read but what the last Plugin card offered, its plugin's id and its count, which are fixed
  // with the call, so its row draws Install only where that card offered it and named its plugin, and a press knows which
  // card it stands under and which plugin it names.
  on('tool.run', { tool: PLUGIN_TOOL }, async ($, e) => {
    if (await inert($)) return { deny: 'The plugin strip is not available in this session.' }
    const surfaces = await $.session.surfaces()
    const card = await read($, lastCard)
    const call: JasonPluginCall = { install: card?.install === true, plugin: card?.plugin ?? null, seq: card?.seq ?? 0, line: null }
    await update($, memberOf(calls, { requestId: e.tool_use_id }), () => call)
    const desktop = surfaces.some(isDecidingSurface)
    const also = await cardGroupFixed($, e.tool_use_id, 'plugin', desktop)
    const drawn = also.drawn || (desktop && call.install && installSentenceOf(call.plugin) !== null)
    return { result: answerSentence(desktop, call.install, call.plugin) + also.said + closing(drawn && !also.gone) }
  }).catch(() => ({ deny: 'The plugin strip could not be drawn. The person says in words whether to install the plugin.' }))

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== PLUGIN_TOOL) return next(e)
    const row = await next(e)
    if ((await inert($)) || e.props.isRunning) return row
    const { Box, Text, Button } = $.ui.resolve(e)
    const member = memberOf(calls, e)
    const call = await read($, member)
    const desktop = isDecidingSurface(e.surface)
    const drawn = call === null ? null : installSentenceOf(call.plugin)
    const beside = await cardGroupDrawn($, e, rows, async () => pressesFrom(await read($, presses)).last)
    if (call === null || !desktop || !call.install || drawn === null) {
      const said = call === null ? NO_CALL : !desktop ? NO_BUTTONS_HERE : NO_INSTALL
      return (
        <Box flexDirection="column">
          {row}
          <Box flexDirection="column" paddingX={1}>
            <Text dimColor>{said}</Text>
          </Box>
          {beside}
        </Box>
      )
    }

    // A press, on the agents strip's rules: where it came from and inert read again; then the one rule of time, in one
    // guarded update; then the session's state. Only then is the sentence sent, as the person's own words, in the press's
    // own handler, so the turn it starts is theirs.
    const handler = async (press: UiPressArgument): Promise<void> => {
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
      let sentRow: Expected | null = null
      try {
        // The sentence names the plugin of the card the strip was called under, read again from the call as it was fixed,
        // and it goes only from the strip under the last Plugin card; one under an older card sends nothing.
        const held = await read($, member)
        const last = await read($, lastCard)
        const sentence = held === null ? null : installSentenceOf(held.plugin)
        if (held === null || sentence === null || last === null || last.seq !== held.seq) {
          await update($, member, kept => (kept === null ? kept : { ...kept, line: LATER_CARD }))
          return
        }
        const { state } = await $.session.info()
        if (!maySendIn(state?.status)) {
          await update($, member, held => (held === null ? held : { ...held, line: STILL_WORKING }))
          return
        }
        await update($, member, held => (held === null ? held : { ...held, line: null }))
        const expected = REVEAL_SENT ? rows.expect(sentence) : null
        const sent = await $.prompt.submit({ text: sentence, asUser: true, consent: INSTALL_CONSENT }).catch(() => null)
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
      // The press has ended; still in its own handler, the person's input, the view follows the message it sent.
      if (sentRow !== null) await revealSent($, sentRow)
    }

    // No hotkey, no autoFocus, no action and no role: only a click or the person's own Enter presses it, and a press backs
    // the turn it starts as the person's.
    return (
      <Box flexDirection="column">
        {row}
        <Box flexDirection="column" paddingX={1}>
          <Text dimColor>{LINE}</Text>
          {call.line === null ? null : <Text>{call.line}</Text>}
          <Box flexDirection="row" flexWrap="wrap" gap={1} rowGap={1}>
            <Button key="plugin:install" variant="primary" onPress={handler}>{INSTALL_WORDS}</Button>
          </Box>
        </Box>
        {beside}
      </Box>
    )
  })
}
