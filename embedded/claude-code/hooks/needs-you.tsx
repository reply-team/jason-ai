import { atom, memberOf, read, update } from 'claude-code'
import type { On } from 'claude-code'

import { isInertSession } from './inert'
import { countOf, DOUBTS_HEADING, readWaiting, textOf } from './needs-you-core'

// The Needs you card: the tool mcp__jason__needs_you and its card under the call's row. This file
// only binds the core (needs-you-core.ts) to the tool and to the drawing.
//
// Read-only. The tool's run reads what waits and keeps it in $.state under the call's id, so a card's
// blocks are fixed at its call: a drawing never gains, loses or reorders one. New items come only on
// a new call or on "Check again", which reads again and decides nothing. A drawing may not write
// state, which is also why the read lives in the run. The deciding buttons are a later unit: they
// will stand where BUTTONS_STAND_HERE is marked.
const TOOL = 'mcp__jason__needs_you'

const kept = atom({ plugin: 'jason', key: 'needsYou' } as const, null, { shape: 'needs-you-1' })

export const registerNeedsYou = (on: On): void => {
  on('session.start', async ($, e, next) => {
    const ran = await next(e)
    // Where the session is itself Jason's work this card offers no tool.
    if (await isInertSession($)) return ran
    await $.tool
      .register({
        name: 'needs_you',
        description:
          'Show what waits on the person: approvals and questions Jason has parked. It only reads and decides nothing.',
        inputSchema: { type: 'object', properties: {} },
        isDeferred: false,
      })
      .catch(() => undefined)
    return ran
  })

  on('tool.run', { tool: TOOL }, async ($, e) => {
    const waiting = await readWaiting((argv, init) => $.process.run(argv, init))
    if (e.tool_use_id !== undefined) await update($, memberOf(kept, { requestId: e.tool_use_id }), () => waiting)
    const surfaces = await $.session.surfaces().catch(() => [])
    return { result: textOf(waiting, surfaces) }
  })

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== TOOL || (await isInertSession($))) return next(e)
    // The row stays; the card is added under it.
    const row = await next(e)
    const { Box, Text, Button } = $.ui.resolve(e)
    const waiting = await read($, memberOf(kept, e))

    // Reads again and replaces the card's blocks; it decides nothing.
    const again = async () => {
      const fresh = await readWaiting((argv, init) => $.process.run(argv, init))
      await update($, memberOf(kept, { requestId: e.requestId }), () => fresh)
    }
    const checkAgain = <Button key="needs-you:again" onPress={again}>Check again</Button>

    const body = () => {
      if (waiting === null) {
        return e.props.isRunning ? (
          <Text dimColor>Reading what waits…</Text>
        ) : (
          <Box flexDirection="column">
            <Text dimColor>Not read yet.</Text>
            {checkAgain}
          </Box>
        )
      }
      if (waiting.status === 'unavailable') {
        return (
          <Box flexDirection="column">
            <Text color="red">{waiting.line}</Text>
            {checkAgain}
          </Box>
        )
      }
      const empty = waiting.approvals.length + waiting.questions.length === 0
      // Everything a person or a provider wrote is plain Text, never Markdown: shown, not run.
      return (
        <Box flexDirection="column">
          <Text bold>{`Needs you · ${countOf(waiting)}`}</Text>
          {empty ? <Text>Nothing is waiting for your decision.</Text> : null}
          {waiting.approvals.map(a => (
            <Box flexDirection="column" marginTop={1}>
              <Text bold>{a.what}</Text>
              {a.to ? <Text>{`To ${a.to}`}</Text> : null}
              {a.from ? <Text>{`From ${a.from}`}</Text> : null}
              {a.channel ? <Text>{`Channel ${a.channel}`}</Text> : null}
              {a.campaign ? <Text dimColor>{`Campaign: ${a.campaign}`}</Text> : null}
              {a.follows ? <Text>{`Follows: ${a.follows}`}</Text> : null}
              {a.subject ? <Text bold>{a.subjectNotSent ? `Subject (not sent): ${a.subject}` : `Subject: ${a.subject}`}</Text> : null}
              {a.detailUnread ? <Text color="red">Its detail could not be read.</Text> : null}
              {a.body ? <Text>{a.body}</Text> : null}
              {a.intent ? <Text>{a.intent}</Text> : null}
              {a.doubts.length > 0 ? <Text bold>{DOUBTS_HEADING}</Text> : null}
              {a.doubts.map(d => (
                <Box flexDirection="column">
                  <Text>{d.said}</Text>
                  {d.note ? <Text dimColor>{d.note}</Text> : null}
                </Box>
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
              {q.detailUnread ? (
                <Text color="red">Its detail could not be read.</Text>
              ) : q.options.length > 0 ? (
                q.options.map(o => <Text>{`• ${o.label}${o.detail ? ` — ${o.detail}` : ''}`}</Text>)
              ) : (
                <Text dimColor>No options: answered in words.</Text>
              )}
              {/* BUTTONS_STAND_HERE: one button per option, a later unit */}
            </Box>
          ))}
          {waiting.hasMore ? <Text dimColor>And more is waiting than is shown here.</Text> : null}
          {checkAgain}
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
