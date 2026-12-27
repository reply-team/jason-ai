import { atom, memberOf, read, update } from 'claude-code'
import type { EngineInterface, On, UiPressArgument } from 'claude-code'

import type { JasonDecideCall } from '../types'
import {
  accountOf, answerSentence, APPROVE_LABEL, askedOf, askedLimit, askedToReject, blockOf, CANCEL_LABEL, EARLIER_SESSION,
  IN_WORDS, isAsking, isDecidingSurface, isDrawnAsSuccess, isFinal, isItemId, isLaunchedRun, lastPressOf, momentOf, noPresses,
  NOT_AN_ID, NOT_THROUGH, pressApproval, pressDecision, REJECT_LABEL, REJECT_QUESTION, rejectCancelled, slotOf,
} from './decide-core'
import type { Block, Change, Environment, Platform, RunResult } from './decide-core'
import type { RowWatch } from './agents-core'
import { closing } from './card-core'
import { cardGroupDrawn, cardGroupFixed, cardGroupPressed } from './card'
import { INSTALLATION_FILE, installationOf, runnerFor } from './installation'
import type { ProcessRun } from './installation'

// The decide strip: a tool the model calls right after the Needs you card, and under its row one line per item with
// the person's own buttons. The tool reads each item once and fixes the blocks; it decides nothing. A press runs in
// a Button's handler alone, by the rules of decide-core.ts, and tells the model nothing.

/** The name the plugin registers; the model sees the tool as `mcp__jason__decide`. */
export const DECIDE = 'decide'
export const DECIDE_TOOL = 'mcp__jason__decide'

// A call stored by an earlier shape of the strip (one with no data directory, say) reads as no call: no button.
const calls = atom({ plugin: 'jason', key: 'decideCalls' } as const, null, { shape: 'decide-call-2' })
// Since decide-presses-4 the presses hold the strip's moment, one for the session (its last press, or its last deciding
// command's end, whichever is later), and the question is a plain flag; a value of an earlier shape reads as none.
const presses = atom({ plugin: 'jason', key: 'decidePresses' } as const, noPresses, { shape: 'decide-presses-4' })

/** The space between the buttons of a row, in cells. */
const ROW_GAP = 1
/**
 * The confirming Reject's margin before it, beside the row's gap: three gaps more, so the confirmation stands well
 * clear of the place the first Reject took, whatever the face draws Cancel at.
 */
const CONFIRM_GAP = 3 * ROW_GAP

const DESCRIPTION = [
  'Call this right after show_needs drew the Needs you card, with the items that card showed and the mark it gave',
  'each one. In Claude Code\'s desktop app the person\'s own Approve, Reject and option buttons then stand right under',
  'the card, for a letter or a question; anywhere else, and for any other approval, the person decides in words.',
  'It decides nothing and is read-only: only the person\'s press decides, and you are never told of a press;',
  'read the items again later to learn what was decided. An item passed without its mark, or whose text changed',
  'since the card, gets no button. Do not call it for items the card did not show. Refresh stands under the decisions.',
  'Call it alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides the',
  'buttons. End with a short line of text to the person.',
].join(' ')

const INPUT_SCHEMA = {
  type: 'object',
  properties: {
    items: {
      type: 'array',
      maxItems: askedLimit,
      description: 'The approvals (apr_...) and questions (dec_...) the card just showed, each with the mark the card gave it.',
      items: {
        type: 'object',
        properties: { id: { type: 'string' }, mark: { type: 'string' } },
        required: ['id', 'mark'],
      },
    },
  },
  required: ['items'],
} as const

type Engine = Pick<EngineInterface, 'env' | 'process' | 'plugin'>

// Each variable by its literal name, so `claude plugin validate` lists every one the module reads.
async function environment($: Engine): Promise<Environment> {
  const [USERNAME, USER, JASON_ATTEMPT_ID, JASON_CONFINED, JASON_CHAT_TURN] = await Promise.all([
    $.env.get('USERNAME'), $.env.get('USER'), $.env.get('JASON_ATTEMPT_ID'), $.env.get('JASON_CONFINED'), $.env.get('JASON_CHAT_TURN'),
  ])
  const read = { USERNAME, USER, JASON_ATTEMPT_ID, JASON_CONFINED, JASON_CHAT_TURN }
  return Object.fromEntries(Object.entries(read).filter(([, value]) => value !== undefined)) as Environment
}

const processRun = ($: Engine): ProcessRun => async (argv, init) => {
  // In the plugin's own folder, never the project the session stands in.
  const ran = await $.process.run(argv, { ...init, cwd: $.plugin.root })
  // A cut answer is no answer: it then reads as something that is not the item, and nothing is decided.
  const stdout = ran.isStdoutTruncated ? '' : ran.stdout
  return { exitCode: ran.exitCode, stdout, stderr: ran.stderr } satisfies RunResult
}

/** The tool as register.ts registers it at the session's start. */
export const decideTool = { name: DECIDE, description: DESCRIPTION, inputSchema: INPUT_SCHEMA, isDeferred: false } as const

/** Why auto mode's classifier need not be asked about the model's call of this tool: the reason beside the allow. */
export const DECIDE_JUDGED =
  'Jason\'s decide strip only reads the items the card showed and draws the person\'s own buttons under it, Approve, Reject and a question\'s options, which record a decision only when pressed, and Refresh, which only sends a fixed sentence as the person\'s message; it decides nothing.'

export const registerDecide = (on: On, rows: RowWatch): void => {
  // Auto mode's question about the model's call, answered in its classifier's place (README, "Auto mode"): whatever
  // the input, the run below only reads each item through `jason approval get` or `jason decision get` and fixes what
  // the row draws, and every decision is the person's own press. Never in a person's place: this event is raised only
  // where the classifier would be asked, after every rule, hook and check a person may answer. An organization's
  // ceiling, or one that cannot be read, is answered by what lies beneath, and so is every call in one of Jason's own
  // runs, where no tool is registered. No `.catch`: a hook that fails is skipped, and the classifier decides.
  on('tool.judge', { tool: DECIDE_TOOL }, async ($, e, next) =>
    e.ceiling !== undefined || e.isCeilingUnread === true || isLaunchedRun(await environment($)) ? next(e) : { decision: 'allow', reason: DECIDE_JUDGED })

  // The model's call: each item read once, the blocks fixed in $.state for the row to draw. Reads only.
  on('tool.run', { tool: DECIDE_TOOL }, async ($, e) => {
    const env = await environment($)
    if (isLaunchedRun(env)) return { deny: 'The decide strip is not available in this session.' }
    const asked = askedOf(e)
    // Kept before the items are read, so the card's own buttons stand whatever those reads come to.
    const also = await cardGroupFixed($, e.tool_use_id, 'needs', (await $.session.surfaces()).some(isDecidingSurface))
    const [{ platform }, surfaces] = await Promise.all([$.session.info(), $.session.surfaces()])
    const account = accountOf(platform as Platform | undefined, env)
    const text = await $.fs.read(`${$.plugin.root}/${INSTALLATION_FILE}`).catch(() => null)
    const installation = installationOf(text, platform as Platform | undefined)
    const blocks: Block[] = []
    for (const item of asked) {
      // The id's shape first, whatever else stands in the way: words the model passed are never drawn as a name.
      if (!isItemId(item.id)) blocks.push(NOT_AN_ID)
      else if (!installation.ok) blocks.push({ kind: 'shut', id: item.id, line: item.id, note: installation.sentence })
      else blocks.push(await blockOf(runnerFor(installation, processRun($)), item))
    }
    const call: JasonDecideCall = {
      account,
      installation: installation.ok ? { executable: installation.executable, dataDir: installation.dataDir } : null,
      blocks,
    }
    await update($, memberOf(calls, { requestId: e.tool_use_id }), () => call)
    // Where the session draws as the model calls: the sentence names buttons only where the desktop app draws them.
    const desktop = surfaces.some(isDecidingSurface)
    const may = desktop && account !== null && installation.ok
    const some = may && blocks.some(block => block.kind === 'open')
    // With none open the answer asks for the card again, so this call is not the turn's last.
    const again = may && !some
    return { result: answerSentence(blocks, { account, installation: installation.ok ? null : installation.sentence, desktop }) + also.said + closing((some || also.drawn) && !also.gone && !again) }
  }).catch(() => ({ deny: 'The decide strip could not be drawn. The person decides in words, as the approvals-and-questions skill says.' }))

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== DECIDE_TOOL) return next(e)
    const row = await next(e)
    if (isLaunchedRun(await environment($)) || e.props.isRunning) return row
    const { Box, Text, Button } = $.ui.resolve(e)
    const call = await read($, memberOf(calls, e))
    const beside = await cardGroupDrawn($, e, rows, async () => lastPressOf(await read($, presses)))
    if (call === null) {
      // No call is recorded for the row: one of this session that errored, was refused or stopped says so; any other
      // is a row of an earlier session, whose state this session never held.
      const why = e.props.isErrored || e.props.isInterrupted ? NOT_THROUGH : EARLIER_SESSION
      return (
        <Box flexDirection="column">
          {row}
          <Text dimColor>{why}</Text>
          {beside}
        </Box>
      )
    }
    const held = await read($, presses)
    const deciding = isDecidingSurface(e.surface) && call.account !== null && call.installation !== null
    const change: Change = fn => update($, presses, fn)

    // A handler acts on the id its block was fixed for, and on nothing the drawing holds since. It is built at each
    // draw from the call read at the draw, which is sound only because a call's blocks never change once fixed;
    // whatever moves between presses (in flight, settled, the question) the core reads afresh through `change`.
    type Act = 'approve' | 'ask' | 'cancel' | 'reject' | { readonly index: number }
    const handler = (block: Extract<Block, { kind: 'open' }>, act: Act) =>
      async (press: UiPressArgument): Promise<void> => {
        if (!isDecidingSurface(press.surface) || call.account === null || call.installation === null) return
        // A press of the card's own button in this row may have moved it: for a second after one, nothing here acts.
        if (await cardGroupPressed($)) return
        const slot = slotOf(e.requestId, block.id)
        // Every press's moment, by the engine's clock and by its shape (decide-core.ts, momentOf): R1 holds a press of any
        // button for decideWaitMs after the strip's moment, the last press or the last deciding command's end
        // (mayDecideAt). A press with no moment does nothing and changes nothing, whichever the button.
        const at = momentOf(await $.clock.now().catch(() => null))
        if (at === null) return
        // Cancel, and Approve at the question, run nothing: the question goes, and Approve and Reject come back.
        if (act === 'cancel') {
          await change(state => rejectCancelled(state, slot, at))
          return
        }
        // The first Reject runs nothing either: it only turns the block to Desktop's question.
        if (act === 'ask') {
          await change(state => askedToReject(state, block.id, slot, at))
          return
        }
        const run = runnerFor({ ok: true, ...call.installation }, processRun($))
        // The command's end is read by the same clock and moves the strip's moment: the block is drawn again, and the
        // rows under it move, only when it ends (decide-core.ts, settledWith).
        const one = { call: e.requestId, block, account: call.account, at, clock: () => $.clock.now() }
        if (act === 'approve' || act === 'reject') await pressApproval(run, change, one, act)
        else await pressDecision(run, change, one, act.index)
      }

    const buttons = (block: Extract<Block, { kind: 'open' }>) => {
      if (!deciding) return null
      if (held.busy[block.id] === true) return <Text dimColor>Recording…</Text>
      // No hotkey, no autoFocus and no action on a deciding button: only a click or the person's own Enter presses it.
      if (block.id.startsWith('apr_')) {
        if (isAsking(held, slotOf(e.requestId, block.id))) {
          // Desktop's second step and its words, in a row of the strip's own. R2, by place: in one block a place never
          // changes its meaning to a different decision, for a click that comes later than a second on a screen that
          // has not shown the change yet. The question's row keeps the first row's Approve, the same button (its label
          // and look, so the places beside it do not move), which here only takes the question away, as Cancel does;
          // Cancel stands where the first Reject stood; and the confirming Reject stands third, where no button of the
          // first row stood, a wider gap away (`CONFIRM_GAP`), so a Cancel drawn a little narrower than the first Reject
          // in some face never brings it under that Reject's right edge. Neither row wraps: a wrapped row would move
          // a block's height at a press, and with it every row beneath. R1, by time, holds every faster second click.
          return (
            <Box flexDirection="column">
              <Text>{REJECT_QUESTION}</Text>
              <Box flexDirection="row" flexWrap="nowrap" gap={ROW_GAP}>
                <Button key={`${block.id}:approve`} variant="primary" onPress={handler(block, 'cancel')}>{APPROVE_LABEL}</Button>
                <Button key={`${block.id}:reject:cancel`} onPress={handler(block, 'cancel')}>{CANCEL_LABEL}</Button>
                <Box marginLeft={CONFIRM_GAP}>
                  <Button key={`${block.id}:reject:confirm`} onPress={handler(block, 'reject')}>{REJECT_LABEL}</Button>
                </Box>
              </Box>
            </Box>
          )
        }
        return (
          <Box flexDirection="row" flexWrap="nowrap" gap={ROW_GAP}>
            <Button key={`${block.id}:approve`} variant="primary" onPress={handler(block, 'approve')}>{APPROVE_LABEL}</Button>
            <Button key={`${block.id}:reject`} onPress={handler(block, 'ask')}>{REJECT_LABEL}</Button>
          </Box>
        )
      }
      // A question's options wrap rather than be cut: a press of one decides, with no second step drawn in its row.
      return (
        <Box flexDirection="row" flexWrap="wrap" gap={ROW_GAP} rowGap={ROW_GAP}>
          {block.options.map((label, index) => label === null ? null : (
            <Button key={`${block.id}:option:${index}`} label={label} onPress={handler(block, { index })} />
          ))}
        </Box>
      )
    }

    // A block's box is keyed by its place, fixed at the call: what the model passed never names anything drawn.
    const lines = call.blocks.map((block, place) => {
      if (block.kind === 'shut') {
        return (
          <Box key={`block:${place}`} flexDirection="column">
            <Text bold>{block.line}</Text>
            <Text dimColor>{block.note}</Text>
          </Box>
        )
      }
      const outcome = held.settled[slotOf(e.requestId, block.id)]
      return (
        <Box key={`block:${place}`} flexDirection="column">
          <Text bold>{block.line}</Text>
          {/* An approval and an answer in the success colour; a rejection, which ended the work, and an item gone
              for another reason in the plain one: on a slow screen the colour is what a person reads first. */}
          {outcome !== undefined && (outcome.kind === 'decided' || outcome.kind === 'gone')
            ? isDrawnAsSuccess(outcome) ? <Text color="green">{outcome.line}</Text> : <Text>{outcome.line}</Text>
            : null}
          {outcome !== undefined && 'note' in outcome && outcome.note !== undefined ? <Text dimColor>{outcome.note}</Text> : null}
          {isFinal(outcome) ? null : buttons(block)}
        </Box>
      )
    })

    const why = !isDecidingSurface(e.surface) ? IN_WORDS
      : call.installation === null ? null
        : call.account === null ? 'No buttons to decide with: this session\'s account name cannot stand as the person. Decide these in words.'
          : null
    return (
      <Box flexDirection="column">
        {row}
        <Box flexDirection="column" paddingX={1}>
          {lines}
          {why === null ? null : <Text dimColor>{why}</Text>}
        </Box>
        {beside}
      </Box>
    )
  })
}
