import { expect, test } from 'claude-code/testing'

import { markOf, markPreimage } from './decide-mark'
import type { Item } from './decide-core'

// The three worked examples of the README: the server computes the same marks over the same JSON, so these exact
// inputs and marks are copied into its tests too. Their subject hashes are made up, not the runtime's own.

const letter = JSON.parse(String.raw`{"id":"apr_01","operation":"message.send","status":"pending","subject_hash":"sha256:5d41402abc4b2a76b9719d911017c592ae16c5f8e7e1b3c5d2b4f6a8c0e2d4f6","subject":{"input":{"args":{"channel":"email","sender":{"external_id":"s_12","address":"robin@example.test"},"message":{"format":"email","subject":"Selo’s month-end","body":"Hi Joana,\n\nWould Thursday work?\n\nRobin"}},"follows":{"work_item":"wi_07","operation":"message.send","reference":"m_501","because":"line_root"}}},"preview":{"summary":"Send joana@example.test a message by email","contact":{"id":"cnt_1","name":"Joana Matos","channel":"email","value":"joana@example.test"},"doubts":[{"source":"ask_person","by":{"type":"role","id":"writer"},"role":null,"code":"sensitive_topic","note":"She asked about the price.","line":null}]}}`) as Item
const reply = JSON.parse(String.raw`{"id":"apr_02","operation":"conversation.reply","status":"pending","subject_hash":"sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08","subject":{"input":{"args":{"channel":"email","thread":{"external_id":"t_501"},"body":"Thanks Kai, Thursday at ten works for me."},"follows":null}},"preview":{"summary":"Reply in thread t_501 by email","contact":{"id":"cnt_1","name":"Kai Lindt","channel":"email","value":"kai@example.test"},"doubts":null}}`) as Item
const question = JSON.parse(String.raw`{"id":"dec_03","status":"pending","question":"Add LinkedIn for the twelve who have not replied?","options":[{"label":"Yes, add LinkedIn","detail":"An invitation with no note, then one message."},{"label":"Não agora","detail":null}]}`) as Item

const copy = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T
type Mutable = { [key: string]: Mutable | unknown }
const at = (value: unknown, ...path: string[]): Mutable => path.reduce((v, k) => (v as Mutable)[k] as Mutable, value as Mutable)

test('the worked examples give the marks the README states', async () => {
  expect(await markOf(letter)).toBe('73165c18fc829e9a')
  expect(await markOf(reply)).toBe('ec3f9745549faf88')
  expect(await markOf(question)).toBe('5ab9ac37e9704973')
})

test('the preimage is netstrings over UTF-8, an absent field a dash', () => {
  const text = new TextDecoder().decode(markPreimage(reply) ?? new Uint8Array())
  expect(text).toBe('12:jason-mark-1,8:approval,6:apr_02,71:sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08,'
    + '18:conversation.reply,30:Reply in thread t_501 by email,9:Kai Lindt,5:email,16:kai@example.test,1:0,')
  const options = new TextDecoder().decode(markPreimage(question) ?? new Uint8Array())
  expect(options).toContain('10:Não agora,-,')
})

test('the letter is in the mark through the runtime subject hash, which changes with any member of the subject', async () => {
  const body = copy(letter)
  at(body, 'subject', 'input', 'args', 'message')['body'] = 'Hi Joana,\n\nWould Thursday work?\n\nRobin '
  ;(body as Mutable)['subject_hash'] = 'sha256:6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b'
  expect(await markOf(body)).toBe('2f0fe71c93227ece')
  // A member no list of fields named: a second channel on the contact, with the hash the runtime then gives.
  const channel = copy(letter)
  at(channel, 'subject', 'input')['contacts'] = [{ id: 'cnt_1', channels: [
    { channel: 'email', value: 'joana@example.test', primary: true }, { channel: 'email', value: 'joana.m@example.test', primary: false },
  ] }]
  ;(channel as Mutable)['subject_hash'] = 'sha256:d4735e3a265e16eee03f59718b9b5d03019c07d8b6c51f90da3a666eec13ab35'
  expect(await markOf(channel)).toBe('4ab82051426432bf')
  // The subject is the runtime's to hash: a member changed under an unchanged hash leaves the mark as it is.
  const unhashed = copy(letter)
  at(unhashed, 'subject', 'input', 'args', 'message')['body'] = 'Other words.'
  expect(await markOf(unhashed)).toBe('73165c18fc829e9a')
})

test('what the card shows of the preview changes the mark', async () => {
  for (const [path, value] of [
    [['preview', 'contact', 'value'], 'joana.m@example.test'],
    [['preview', 'contact', 'name'], 'Joana M.'],
    [['preview', 'summary'], 'Send someone else a message'],
    [['operation'], 'conversation.reply'],
  ] as const) {
    const changed = copy(letter)
    at(changed, ...path.slice(0, -1))[path.at(-1) as string] = value
    expect(await markOf(changed)).not.toBe('73165c18fc829e9a')
  }
  const doubt = copy(letter)
  ;(at(doubt, 'preview')['doubts'] as Mutable[]).push({ source: 'review', code: 'tone', note: 'Too short.' })
  expect(await markOf(doubt)).not.toBe('73165c18fc829e9a')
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
  // An empty field and an absent one differ.
  const empty = copy(reply)
  at(empty, 'preview', 'contact')['name'] = ''
  const absent = copy(reply)
  at(absent, 'preview', 'contact')['name'] = null
  expect(await markOf(empty)).not.toBe(await markOf(absent))
})

test('what the card does not show leaves the mark as it is: the status, who decided and when', async () => {
  const decided = { ...copy(letter), status: 'approved', decided_by: { type: 'human', id: 'ada' }, decided_at: '2026-11-29T10:00:00Z', requested_at: 'x' }
  expect(await markOf(decided as Item)).toBe('73165c18fc829e9a')
})

test('an item the rule cannot read whole has no mark', async () => {
  const number = copy(letter)
  at(number, 'preview', 'contact')['value'] = 7
  const list = copy(letter)
  at(list, 'preview')['summary'] = ['Send']
  const through = copy(letter)
  at(through, 'preview')['contact'] = 'Joana'
  const noHash = copy(letter) as Mutable
  delete noHash['subject_hash']
  const numberHash = { ...copy(letter), subject_hash: 7 }
  const doubts = copy(letter)
  at(doubts, 'preview')['doubts'] = { note: 'x' }
  const option = copy(question)
  ;(option['options'] as unknown[])[0] = 'Yes'
  for (const item of [number, list, through, noHash, numberHash, doubts, option, { ...copy(letter), id: 'wi_1' }, { ...copy(letter), id: 7 }]) {
    expect(await markOf(item as Item)).toBeNull()
  }
})

test('an absent field and a null field are the same, a missing list is no item', async () => {
  const noDoubts = copy(reply)
  delete at(noDoubts, 'preview')['doubts']
  expect(await markOf(noDoubts)).toBe('ec3f9745549faf87')
  const emptyDoubts = copy(reply)
  at(emptyDoubts, 'preview')['doubts'] = []
  expect(await markOf(emptyDoubts)).toBe('ec3f9745549faf87')
})
