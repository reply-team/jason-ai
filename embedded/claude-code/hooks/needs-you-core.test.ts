import { expect, test } from 'claude-code/testing'

import { approvalGet, approvalList, decisionGet, decisionList } from './needs-you-fixtures'
import { closingSentence, getArgv, INERT_NAMES, isId, isInert, listArgv, readWaiting, textOf } from './needs-you-core'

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
  for (const n of INERT_NAMES) expect(isInert({ [n]: 'x' })).toBe(true)
})

test('the text names ids, recipients and subjects, never a body; the closing is its own function', async () => {
  const state = await readWaiting(run)
  const text = textOf(state, ['desktop'])
  expect(text).toContain('subject "Notes from the meetup"')
  expect(text).not.toContain('thanks for the talk')
  expect(text.endsWith(closingSentence(['desktop']))).toBe(true)
})
