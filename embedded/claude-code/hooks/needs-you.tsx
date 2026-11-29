import { atom, memberOf, read, update } from 'claude-code'
import type { On } from 'claude-code'

import { countOf, readWaiting, textOf } from './needs-you-read'

// The Needs you card: the tool mcp__jason__needs_you and its card under the call's row.
//
// Read-only. The tool's run reads what waits (needs-you-read.ts) and keeps it in $.state under the
// call's id, so the card draws what the model was told and no render spawns a process. A drawing may
// not write state, which is why the read lives in the run and not in the render. The deciding
// buttons are a separate, later unit: they will stand where BUTTONS_STAND_HERE is marked.
const TOOL = 'mcp__jason__needs_you'

const kept = atom({ plugin: 'jason', key: 'needsYou' } as const, null, { shape: 'needs-you-1' })

export const registerNeedsYou = (on: On): void => {
  on('session.start', async ($, e, next) => {
    const ran = await next(e)
    await $.tool.register({
      name: 'needs_you',
      description:
        'Show what waits on the person: approvals and questions Jason has parked. It only reads and decides nothing; ' +
        'the person decides with the buttons on the card it draws.',
      inputSchema: { type: 'object', properties: {} },
      isDeferred: false,
    })
    return ran
  })

  on('tool.run', { tool: TOOL }, async ($, e) => {
    const waiting = await readWaiting((argv, init) => $.process.run(argv, init))
    if (e.tool_use_id !== undefined) await update($, memberOf(kept, { requestId: e.tool_use_id }), () => waiting)
    return { result: textOf(waiting) }
  })

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== TOOL) return next(e)
    // The row stays; the card is added under it.
    const row = await next(e)
    const { Box, Text } = $.ui.resolve(e)
    const waiting = await read($, memberOf(kept, e))

    const body = () => {
      if (waiting === null) {
        return e.props.isRunning ? (
          <Text dimColor>Reading what waits…</Text>
        ) : (
          <Text dimColor>Ask Jason to show what needs you, and it is read again.</Text>
        )
      }
      if (waiting.status === 'unavailable') return <Text color="red">{waiting.line}</Text>
      const empty = waiting.approvals.length + waiting.questions.length === 0
      // A letter and a question are plain Text, never Markdown: what a provider or a person wrote is shown, not run.
      return (
        <Box flexDirection="column">
          <Text bold>{`Needs you · ${countOf(waiting)}`}</Text>
          {empty ? <Text>Nothing is waiting for your decision.</Text> : null}
          {waiting.approvals.map(a => (
            <Box flexDirection="column" marginTop={1}>
              <Text bold>{`${a.what}${a.to ? ` to ${a.to}` : ''}`}</Text>
              {a.campaign ? <Text dimColor>{`Campaign: ${a.campaign}`}</Text> : null}
              {a.lines.map(l => (
                <Text>{l}</Text>
              ))}
              {/* BUTTONS_STAND_HERE: Approve and Reject, a later unit */}
            </Box>
          ))}
          {waiting.questions.map(q => (
            <Box flexDirection="column" marginTop={1}>
              <Text bold>{q.question}</Text>
              {q.campaign || q.to ? (
                <Text dimColor>{[q.to, q.campaign && `Campaign: ${q.campaign}`].filter(Boolean).join(' · ')}</Text>
              ) : null}
              {q.options.length > 0 ? (
                q.options.map(o => <Text>{`• ${o.label}${o.detail ? ` — ${o.detail}` : ''}`}</Text>)
              ) : (
                <Text dimColor>No options: answered in words.</Text>
              )}
              {/* BUTTONS_STAND_HERE: one button per option, a later unit */}
            </Box>
          ))}
          {waiting.hasMore ? <Text dimColor>And more is waiting than is shown here.</Text> : null}
        </Box>
      )
    }

    // The border and the fill sit on the outer Box that holds the row and the card, so a mobile app
    // draws a card and not one quiet line.
    return (
      <Box flexDirection="column" borderStyle="round" backgroundColor="#1c7ed611">
        {row}
        <Box flexDirection="column" paddingX={1}>
          {body()}
        </Box>
      </Box>
    )
  })
}
