import { expect, test } from 'claude-code/testing'

import { markOf, markPreimage } from './decide-mark'
import type { Item } from './decide-core'

// The three worked examples of the README: the server computes the same marks over the same JSON, so these exact
// inputs and marks are copied into its tests too.

const letter = JSON.parse(String.raw`{"id":"apr_01","operation":"message.send","status":"pending","subject":{"input":{"args":{"channel":"email","sender":{"external_id":"s_12","address":"robin@example.test"},"message":{"format":"email","subject":"Selo’s month-end","body":"Hi Joana,\n\nWould Thursday work?\n\nRobin"}},"follows":{"work_item":"wi_07","operation":"message.send","reference":"m_501","because":"line_root"}}},"preview":{"summary":"Send joana@example.test a message by email","contact":{"id":"cnt_1","name":"Joana Matos","channel":"email","value":"joana@example.test"},"doubts":[{"source":"ask_person","by":{"type":"role","id":"writer"},"role":null,"code":"sensitive_topic","note":"She asked about the price.","line":null}]}}`) as Item
const reply = JSON.parse(String.raw`{"id":"apr_02","operation":"conversation.reply","status":"pending","subject":{"input":{"args":{"channel":"email","thread":{"external_id":"t_501"},"body":"Thanks Kai, Thursday at ten works for me."},"follows":null}},"preview":{"summary":"Reply in thread t_501 by email","contact":{"id":"cnt_1","name":"Kai Lindt","channel":"email","value":"kai@example.test"},"doubts":null}}`) as Item
const question = JSON.parse(String.raw`{"id":"dec_03","status":"pending","question":"Add LinkedIn for the twelve who have not replied?","options":[{"label":"Yes, add LinkedIn","detail":"An invitation with no note, then one message."},{"label":"Não agora","detail":null}]}`) as Item

const copy = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T
type Mutable = { [key: string]: Mutable | unknown }
const at = (value: unknown, ...path: string[]): Mutable => path.reduce((v, k) => (v as Mutable)[k] as Mutable, value as Mutable)

test('the worked examples give the marks the README states', async () => {
  expect(await markOf(letter)).toBe('02b703f0e1a7497e')
  expect(await markOf(reply)).toBe('e81d8c407d9a263d')
  expect(await markOf(question)).toBe('5ab9ac37e9704973')
})

test('the preimage is netstrings over UTF-8, an absent field a dash', () => {
  const text = new TextDecoder().decode(markPreimage(reply) ?? new Uint8Array())
  expect(text).toBe('12:jason-mark-1,8:approval,6:apr_02,18:conversation.reply,30:Reply in thread t_501 by email,'
    + '5:email,-,-,9:Kai Lindt,5:email,16:kai@example.test,5:t_501,-,-,-,-,-,41:Thanks Kai, Thursday at ten works for me.,-,1:0,')
  const options = new TextDecoder().decode(markPreimage(question) ?? new Uint8Array())
  expect(options).toContain('10:Não agora,-,')
})

test('a change of one letter of what the card shows changes the mark', async () => {
  const body = copy(letter)
  at(body, 'subject', 'input', 'args', 'message')['body'] = 'Hi Joana,\n\nWould Thursday work?\n\nRobin '
  expect(await markOf(body)).toBe('f5deaedbd73bf061')
  for (const [path, value] of [
    [['subject', 'input', 'args', 'message', 'subject'], 'Selo’s month end'],
    [['subject', 'input', 'args', 'sender', 'address'], 'other@example.test'],
    [['preview', 'contact', 'value'], 'joana.m@example.test'],
    [['subject', 'input', 'follows', 'reference'], 'm_502'],
    [['preview', 'summary'], 'Send someone else a message'],
  ] as const) {
    const changed = copy(letter)
    at(changed, ...path.slice(0, -1))[path.at(-1) as string] = value
    expect(await markOf(changed)).not.toBe('02b703f0e1a7497e')
  }
  const doubt = copy(letter)
  ;(at(doubt, 'preview')['doubts'] as Mutable[]).push({ source: 'review', code: 'tone', note: 'Too short.' })
  expect(await markOf(doubt)).not.toBe('02b703f0e1a7497e')
  const option = copy(question)
  ;((option['options'] as Mutable[])[1] as Mutable)['detail'] = 'Keep to email.'
  expect(await markOf(option)).not.toBe('5ab9ac37e9704973')
})

test('field boundaries cannot shift: moving a letter from one field to the next changes the mark', async () => {
  const a = copy(question)
  const b = copy(question)
  ;((a['options'] as Mutable[])[0] as Mutable)['label'] = 'Yes, add LinkedI'
  ;((a['options'] as Mutable[])[0] as Mutable)['detail'] = 'nAn invitation with no note, then one message.'
  expect(await markOf(a)).not.toBe(await markOf(b))
  const empty = copy(reply)
  at(empty, 'subject', 'input', 'args')['note'] = ''
  expect(await markOf(empty)).not.toBe('e81d8c407d9a263d')
})

test('what the card does not show leaves the mark as it is: the status, who decided and when', async () => {
  const decided = { ...copy(letter), status: 'approved', decided_by: { type: 'human', id: 'ada' }, decided_at: '2026-11-29T10:00:00Z', requested_at: 'x' }
  expect(await markOf(decided as Item)).toBe('02b703f0e1a7497e')
})

test('an item the rule cannot read whole has no mark', async () => {
  const number = copy(letter)
  at(number, 'subject', 'input', 'args', 'message')['body'] = 7
  const list = copy(letter)
  at(list, 'subject', 'input', 'args')['channel'] = ['email']
  const through = copy(letter)
  at(through, 'subject', 'input')['args'] = 'email'
  const doubts = copy(letter)
  at(doubts, 'preview')['doubts'] = { note: 'x' }
  const option = copy(question)
  ;(option['options'] as unknown[])[0] = 'Yes'
  for (const item of [number, list, through, doubts, option, { ...copy(letter), id: 'wi_1' }, { ...copy(letter), id: 7 }]) {
    expect(await markOf(item as Item)).toBeNull()
  }
})

test('an absent field and a null field are the same, a missing list is no item', async () => {
  const noDoubts = copy(reply)
  delete at(noDoubts, 'preview')['doubts']
  expect(await markOf(noDoubts)).toBe('e81d8c407d9a263d')
  const emptyDoubts = copy(reply)
  at(emptyDoubts, 'preview')['doubts'] = []
  expect(await markOf(emptyDoubts)).toBe('e81d8c407d9a263d')
})
