import { expect, test } from 'claude-code/testing'

import { approvalGet, approvalList, decisionGet, decisionList } from './needs-you-fixtures'
import { isInert } from './inert'
import { closingSentence, getArgv, isId, line, listArgv, readWaiting, textOf } from './needs-you-core'

// The core runs on plain functions: a runner and values, no engine.
const run = async (argv: readonly string[]) => {
  const [, noun, verb, id] = argv
  const body =
    verb === 'list'
      ? noun === 'approval' ? approvalList : decisionList
      : (noun === 'approval' ? approvalGet : decisionGet)[id ?? '']
  return { exitCode: 0, stdout: JSON.stringify(body), stderr: '' }
}

test('ids are held to their shape', () => {
  expect(isId('apr', 'apr_01HZX3K9QW')).toBe(true)
  expect(isId('apr', 'dec_1')).toBe(false)
  expect(isId('dec', '-dec_1')).toBe(false)
  expect(isId('apr', 'apr_1 --x')).toBe(false)
  expect(isId('apr', '@apr_1')).toBe(false)
})

test('argv carries list and get only', () => {
  expect(listArgv('approval')).toEqual(['jason', 'approval', 'list', '--status', 'pending', '--limit', '10'])
  expect(getArgv('decision', 'dec_1')).toEqual(['jason', 'decision', 'get', 'dec_1'])
})

test('the inert rule', () => {
  expect(isInert({})).toBe(false)
  expect(isInert({ JASON_ATTEMPT_ID: '' })).toBe(false)
  for (const n of ['JASON_ATTEMPT_ID', 'JASON_CONFINED', 'JASON_CHAT_TURN'] as const) expect(isInert({ [n]: 'x' })).toBe(true)
})

test('the text names ids, recipients and subjects, never a body; the closing is its own function', async () => {
  const state = await readWaiting(run)
  const text = textOf(state, ['desktop'])
  expect(text).toContain('subject "Notes from the meetup"')
  expect(text).not.toContain('thanks for the talk')
  expect(text.endsWith(closingSentence(['desktop']))).toBe(true)
})

test('whole escape sequences go, not only the escape character', () => {
  expect(line('a\u001b[31mred\u001b[0m b\u001b]0;title\u0007 c')).toBe('ared b c')
})

test('only pending is waiting, and a failed get is marked, never drawn as whole', async () => {
  const state = await readWaiting(async argv => {
    const [, noun, verb, id] = argv
    if (verb === 'list') {
      const l = noun === 'approval' ? approvalList : decisionList
      return { exitCode: 0, stdout: JSON.stringify({ ...l, items: [...l.items, { ...l.items[0], id: noun === 'approval' ? 'apr_9' : 'dec_9', status: 'approved' }] }), stderr: '' }
    }
    if (id === 'apr_1') return { exitCode: 1, stdout: '{}', stderr: '' }
    if (id === 'apr_2') return { exitCode: 0, stdout: JSON.stringify({ status: 'approved' }), stderr: '' }
    return run(argv)
  })
  if (state.status !== 'ok') throw new Error('expected ok')
  expect(state.approvals.map(a => a.id)).toEqual(['apr_1'])
  expect(state.approvals[0]?.detailUnread).toBe(true)
  expect(state.questions.map(q => q.id)).toEqual(['dec_1'])
  expect(textOf(state)).toContain('its detail could not be read')
})

test('a role-named human doubter reads as the role', async () => {
  const state = await readWaiting(async argv => {
    const [, noun, verb, id] = argv
    if (verb === 'get' && noun === 'approval' && id === 'apr_1') {
      const full = JSON.parse(JSON.stringify(approvalGet.apr_1))
      full.preview.doubts = [{ source: 'review', by: { type: 'human', id: null }, role: 'reviewer', code: 'off_brief', note: null }]
      return { exitCode: 0, stdout: JSON.stringify(full), stderr: '' }
    }
    return run(argv)
  })
  if (state.status !== 'ok') throw new Error('expected ok')
  expect(state.approvals[0]?.doubts[0]?.said).toBe('The reviewer role flagged this: It goes against the brief or its guardrails.')
})
