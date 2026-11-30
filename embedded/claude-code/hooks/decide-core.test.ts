import { expect, test } from 'claude-code/testing'

import {
  accountOf, answerArgv, answerSentence, APPROVE_LABEL, approvalAsDrawn, askedOf, askedToReject, blockOf, CANCEL_LABEL,
  CHANGED_SENTENCE, decidedLine, decideWaitMs, isApprovalId, isAsking, isDecidingArgv, isDecidingSurface, isDecisionId,
  isFinal, isLaunchedRun, lastPressOf, mayDecideAt, messageMoved, nameLine, noPresses, NOT_A_LETTER, NOT_AN_ID,
  pressApproval, pressDecision, questionWithdrawn, REJECT_LABEL, REJECT_QUESTION, rejectCancelled, refusalSentence, saidBy,
  settledWith, slotOf, STALE_SENTENCE, usableAccount, verdictArgv,
} from './decide-core'
import type { Block, Change, Item, Presses, Run, RunResult } from './decide-core'
import { markOf } from './decide-mark'

// Ids of the runtime's own shape: a prefix and 26 uppercase Crockford characters.
const APR_01K5 = 'apr_01K50000000000000000000000'
const APR_1 = 'apr_01JZ0000000000000000000001'
const APR_2 = 'apr_01JZ0000000000000000000002'
const APR_3 = 'apr_01JZ0000000000000000000003'
const APR_9 = 'apr_01JZ0000000000000000000009'
const DEC_01K5 = 'dec_01K50000000000000000000000'
const DEC_1 = 'dec_01JZ0000000000000000000001'
const DEC_2 = 'dec_01JZ0000000000000000000002'
const WI_1 = 'wi_01JZ0000000000000000000001'
const WI_2 = 'wi_01JZ0000000000000000000002'

// The CLI's answers stand in for the runtime: no real `jason` runs in any test.

type Mutable = { [key: string]: unknown }
type World = {
  approvals: Record<string, Mutable>
  decisions: Record<string, Mutable>
  workItems: Record<string, Mutable>
  /** A refusal every deciding command meets, as the CLI prints it. */
  refuse?: { code: string; message: string; exitCode?: number }
  /** Awaited before a deciding command answers, so a test can press again while one is in flight. */
  hold?: Promise<void>
  /** Called as a deciding command arrives, before the runtime looks at the item. */
  before?: () => void
  /** A deciding command that does not finish. */
  crash?: string
}

const answer = (stdout: unknown, exitCode = 0): RunResult => ({
  exitCode,
  stdout: typeof stdout === 'string' ? stdout : JSON.stringify(stdout),
  stderr: '',
})
const refusal = (code: string, message: string, exitCode = 1) => answer({ error: { code, message, retryable: false } }, exitCode)
const copy = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T
const valueOf = (argv: readonly string[], name: string): string | undefined =>
  argv.find(word => word.startsWith(`${name}=`))?.slice(name.length + 1)
const actorOf = (argv: readonly string[]): { type: string; id: string } => {
  const actor = argv[argv.indexOf('--actor') + 1] ?? ''
  return { type: actor.slice(0, actor.indexOf(':')), id: actor.slice(actor.indexOf(':') + 1) }
}

/** The CLI as the strip reaches it, over a world the test holds; every argv it is handed is kept. */
function fakeJason(world: World): { run: Run; runs: string[][] } {
  const runs: string[][] = []
  const run: Run = async argv => {
    runs.push([...argv])
    const [program, noun, verb, id = ''] = argv
    if (program !== 'jason') return answer('', 127)
    if (noun === 'approval' && verb === 'get') {
      const found = world.approvals[id]
      return found ? answer(found) : refusal('approval_not_found', `Approval '${id}' was not found.`)
    }
    if (noun === 'decision' && verb === 'get') {
      const found = world.decisions[id]
      return found ? answer(found) : refusal('decision_not_found', `Decision '${id}' was not found.`)
    }
    if (noun === 'workitem' && verb === 'get') {
      const found = world.workItems[id]
      return found ? answer(found) : refusal('work_item_not_found', `Work item '${id}' was not found.`)
    }
    if (isDecidingArgv(argv)) {
      await world.hold
      world.before?.()
      if (world.crash !== undefined) throw new Error(world.crash)
      if (world.refuse) return refusal(world.refuse.code, world.refuse.message, world.refuse.exitCode)
      const item = noun === 'approval' ? world.approvals[id] : world.decisions[id]
      if (!item) return refusal('not_found', `'${id}' was not found.`)
      if (item['status'] !== 'pending') {
        return refusal(noun === 'approval' ? 'approval_not_pending' : 'decision_not_pending', `'${id}' is ${String(item['status'])}.`, 1)
      }
      if (noun === 'approval') {
        item['status'] = verb === 'approve' ? 'approved' : 'rejected'
        item['decided_by'] = actorOf(argv)
      } else {
        item['status'] = 'answered'
        item['answer'] = valueOf(argv, '--answer') ?? null
        item['chosen_option'] = valueOf(argv, '--option') ?? null
        item['answered_by'] = actorOf(argv)
      }
      return answer(item)
    }
    return answer('', 2)
  }
  return { run, runs }
}

const args = { channel: 'email', message: { format: 'email', subject: 'Notes from the meetup', body: 'Hi Ines, thanks for the talk.' } }
const anApproval = (id = APR_1, operation = 'message.send'): Mutable => ({
  id, work_item_id: WI_1, campaign_id: 'cmp_1', operation, status: 'pending', reason: 'approval_required',
  subject_hash: 'sha256:1',
  subject: { input: { args: copy(args), contacts: [{ id: 'cnt_1' }] }, operation, plugin: 'reply', work_item: WI_1 },
  preview: { summary: 'Send ines@example.test a message by email', contact: { id: 'cnt_1', name: 'Ines Duarte', channel: 'email', value: 'ines@example.test' } },
  plugin_id: 'reply', requested_at: '2026-10-16T09:00:00.000Z', decided_at: null, decided_by: null,
  campaign_name: 'Spring launch', contact_name: 'Ines Duarte', send_modes_unset: [],
})
const aWorkItem = (): Mutable => ({ id: WI_1, contact_id: 'cnt_1', context: { input: copy(args) } })
const aDecision = (id = DEC_1, labels: readonly string[] = ['pause', 'continue']): Mutable => ({
  id, campaign_id: 'cmp_1', work_item_id: WI_2, status: 'pending', question: 'Pause the sequence?',
  options: labels.map(label => ({ label, detail: null })), references: null, raised_at: '2026-10-16T09:00:00.000Z',
  answer: null, chosen_option: null, answered_at: null, answered_by: null, campaign_name: 'Spring launch',
  contact_name: 'Tomas Berg', thread: null,
})
const world = (): World => ({
  approvals: { [APR_1]: anApproval(APR_1), [APR_2]: anApproval(APR_2) },
  decisions: { [DEC_1]: aDecision() },
  workItems: { [WI_1]: aWorkItem() },
})

type Open = Extract<Block, { kind: 'open' }>
/** The block the strip fixes for an item at its call, given the mark the card gave the item as it stands now. */
async function opened(w: World, id: string): Promise<Open> {
  const item = (w.approvals[id] ?? w.decisions[id]) as Item
  const block = await blockOf(fakeJason(w).run, { id, mark: await markOf(item) })
  if (block.kind !== 'open') throw new Error(`not open: ${block.note}`)
  return block
}
/**
 * The moments presses are made at in these tests: each two full waits after the one before, so no press is held by time
 * unless a test names a moment of its own, and a Reject asked a wait before its press (`verdictOf`) is held by none.
 */
let moment = 1_000_000
const later = (): number => (moment += 2 * decideWaitMs)
/** A press at `at`; its command's end is read from `clock`, by default the press's own moment (a command that takes no time). */
const pressOf = (block: Open, call = 'toolu_1', at = later(), clock: () => Promise<number> = async () => at) =>
  ({ call, block, account: 'ada', at, clock })

function presses(): { change: Change; now: () => Presses } {
  let held: Presses = noPresses
  return { change: async fn => (held = fn(held)), now: () => held }
}

/**
 * A verdict as a person gives it: Reject is asked first, as Desktop asks, and pressed again once the wait after that
 * press has passed; Approve is one press.
 */
async function verdictOf(run: Run, change: Change, press: ReturnType<typeof pressOf>, verdict: 'approve' | 'reject') {
  if (verdict === 'reject') await change(held => askedToReject(held, press.block.id, slotOf(press.call, press.block.id), press.at - decideWaitMs))
  return pressApproval(run, change, press, verdict)
}

const deciding = (runs: readonly string[][]) => runs.filter(isDecidingArgv)

// --- The commands ---------------------------------------------------------------------------------------------

test('Approve and Reject stand for the commands Desktop runs, as the person, with no reason', () => {
  expect(verdictArgv(APR_01K5, 'approve', 'ada')).toEqual(['jason', 'approval', 'approve', APR_01K5, '--actor', 'human:ada'])
  expect(verdictArgv(APR_01K5, 'reject', 'Ada Lovelace')).toEqual(['jason', 'approval', 'reject', APR_01K5, '--actor', 'human:Ada Lovelace'])
  expect(answerArgv(DEC_01K5, 'pause', 'ada'))
    .toEqual(['jason', 'decision', 'answer', DEC_01K5, '--answer=pause', '--option=pause', '--actor', 'human:ada'])
  for (const argv of [verdictArgv(APR_1, 'approve', 'ada'), verdictArgv(APR_1, 'reject', 'ada'), answerArgv(DEC_1, 'x', 'ada')]) {
    expect(argv.some(word => word.startsWith('--reason'))).toBe(false)
  }
})

test('an option travels as its exact label in one word, whatever letters it holds', () => {
  for (const label of ['--actor=role:x', '-x', '--', '"quoted" and \'single\'', '@file', '@C:\\words.txt', 'a=b:c', ' spaced ', 'line\nbreak']) {
    const argv = answerArgv(DEC_1, label, 'ada')
    expect(argv).toHaveLength(8)
    expect(argv[4]).toBe(`--answer=${label}`)
    expect(argv[5]).toBe(`--option=${label}`)
    expect(argv.slice(6)).toEqual(['--actor', 'human:ada'])
  }
})

test('no command is built for an identifier or an account the strip does not hold to its rule', () => {
  expect(() => verdictArgv('--actor=role:x', 'approve', 'ada')).toThrow()
  expect(() => verdictArgv(DEC_1, 'approve', 'ada')).toThrow()
  expect(() => answerArgv(APR_1, 'x', 'ada')).toThrow()
  expect(() => verdictArgv(APR_1, 'approve', '')).toThrow()
  expect(() => verdictArgv(APR_1, 'approve', 'role:x')).toThrow()
  expect(() => answerArgv(DEC_1, '', 'ada')).toThrow()
})

// --- Who presses, and where -----------------------------------------------------------------------------------

test('an account stands as the system gives it, or not at all', () => {
  for (const name of ['ada', 'Ada Lovelace', 'a.b_c-d', 'Ада', '用户']) expect(usableAccount(name)).toBe(true)
  for (const name of ['', ' ada', 'ada ', 'ada:x', 'ada"', "o'neil", 'a\\b', 'a'.repeat(101), undefined, 7]) {
    expect(usableAccount(name)).toBe(false)
  }
})

test('the account is USERNAME on Windows and USER elsewhere', () => {
  const env = { USERNAME: 'ada', USER: 'bob' }
  expect(accountOf('windows', env)).toBe('ada')
  for (const platform of ['linux', 'macos', 'wsl'] as const) expect(accountOf(platform, env)).toBe('bob')
})

test('no usable account, no account', () => {
  expect(accountOf('windows', { USERNAME: 'ada:role', USER: 'bob' })).toBeNull()
  expect(accountOf('linux', {})).toBeNull()
  expect(accountOf(undefined, { USERNAME: 'ada' })).toBeNull()
})

test('deciding buttons are for Desktop alone: the terminal draws no card page', () => {
  expect(isDecidingSurface('desktop')).toBe(true)
  for (const surface of ['terminal', 'vscode', 'mobile', '']) expect(isDecidingSurface(surface)).toBe(false)
})

for (const mark of ['JASON_ATTEMPT_ID', 'JASON_CONFINED', 'JASON_CHAT_TURN'] as const) {
  test(`${mark}, whatever its value, names a launched run`, () => {
    expect(isLaunchedRun({ USER: 'ada', [mark]: '' })).toBe(true)
    expect(isLaunchedRun({ USER: 'ada', [mark]: '1' })).toBe(true)
  })
}

test('the answer to the model names buttons only where they are drawn, and never a press', () => {
  const open = { kind: 'open', id: APR_1 } as Block
  const shut = { kind: 'shut', id: APR_2, line: 'x', note: 'y' } as Block
  const able = { account: 'ada', installation: null, desktop: true }
  expect(answerSentence([open], able)).toMatch(/buttons for this item are under this call, in Claude Code's desktop app\./)
  expect(answerSentence([open, open, shut], able)).toMatch(/2 items are under this call.* 1 of them has none/)
  expect(answerSentence([shut], able)).toMatch(/None of these has a button.*show_needs/)
  expect(answerSentence([open], { account: null, installation: null, desktop: true })).toMatch(/No buttons are drawn.*in words/)
  expect(answerSentence([open], { account: 'ada', installation: 'Jason is not set up for this plugin.', desktop: true }))
    .toMatch(/No buttons are drawn: Jason is not set up for this plugin\..*in words/)
  // A session the desktop app does not draw has no buttons anywhere: the sentence never points at any.
  expect(answerSentence([open], { account: 'ada', installation: null, desktop: false }))
    .toMatch(/^No buttons are drawn: this session is not open in Claude Code's desktop app\..*in words/)
  for (const blocks of [[open], [shut], []]) {
    for (const gate of [able, { account: null, installation: null, desktop: true }, { ...able, desktop: false }]) {
      const sentence = answerSentence(blocks, gate)
      expect(sentence).toMatch(/You decide none of them/)
      expect(sentence).not.toMatch(/approved|rejected|answered|terminal/i)
    }
  }
})

// --- The blocks, fixed at the call ----------------------------------------------------------------------------

test('the input is held to its shape: ids with their marks, a repeated id once, no more than the card lists', () => {
  expect(askedOf({ items: [{ id: APR_1, mark: '02b703f0e1a7497e' }, { id: APR_1, mark: '0000000000000000' }, { id: DEC_1 }, { mark: 'x' }, APR_9] }))
    .toEqual([{ id: APR_1, mark: '02b703f0e1a7497e' }, { id: DEC_1, mark: null }])
  expect(askedOf({ items: [{ id: APR_1, mark: 'NOT A MARK' }] })).toEqual([{ id: APR_1, mark: null }])
  expect(askedOf(null)).toEqual([])
  expect(askedOf({ items: Array.from({ length: 30 }, (_, i) => ({ id: `apr_${i}` })) })).toHaveLength(10)
})

test('an item that waits and still has the card mark opens, read once at the call', async () => {
  const w = world()
  const { run, runs } = fakeJason(w)
  const mark = await markOf(w.approvals[APR_1] as Item)
  const block = await blockOf(run, { id: APR_1, mark })
  expect(block.kind).toBe('open')
  expect(block.line).toBe('Message to Ines Duarte · Notes from the meetup')
  expect(runs).toEqual([['jason', 'approval', 'get', APR_1]])
  const question = await blockOf(run, { id: DEC_1, mark: await markOf(w.decisions[DEC_1] as Item) })
  expect(question.kind === 'open' && question.options).toEqual(['pause', 'continue'])
  expect(question.line).toBe('Question: Pause the sequence?')
})

test('no mark, no button: an item passed without one is shut', async () => {
  const w = world()
  const block = await blockOf(fakeJason(w).run, { id: APR_1, mark: null })
  expect(block.kind).toBe('shut')
  expect(block.kind === 'shut' && block.note).toMatch(/did not give this one a mark/)
})

test('an item whose text no longer has the card mark is shut at the call', async () => {
  const w = world()
  const mark = await markOf(w.approvals[APR_1] as Item)
  // The runtime hashes the subject anew with the letter: the mark the card gave no longer matches.
  ;((w.approvals[APR_1] as Mutable)['subject'] as { input: { args: { message: Mutable } } }).input.args.message['body'] = 'Other words.'
  ;(w.approvals[APR_1] as Mutable)['subject_hash'] = 'sha256:2'
  const block = await blockOf(fakeJason(w).run, { id: APR_1, mark })
  expect(block.kind === 'shut' && block.note).toBe(CHANGED_SENTENCE)
  const question = await blockOf(fakeJason(w).run, { id: DEC_1, mark: '0000000000000000' })
  expect(question.kind === 'shut' && question.note).toBe(CHANGED_SENTENCE)
})

test('an item that no longer waits is shut with who decided it', async () => {
  const w = world()
  const mark = await markOf(w.approvals[APR_1] as Item)
  Object.assign(w.approvals[APR_1] as Mutable, { status: 'approved', decided_by: { type: 'human', id: 'bob' } })
  const block = await blockOf(fakeJason(w).run, { id: APR_1, mark })
  expect(block.kind === 'shut' && block.note).toBe('Approved by bob')
})

test('an id the strip does not act on is not read, and one that cannot be read is shut', async () => {
  const w = world()
  const { run, runs } = fakeJason(w)
  for (const id of [WI_1, '--actor=role:x', `${APR_1} x`]) expect((await blockOf(run, { id, mark: '02b703f0e1a7497e' })).kind).toBe('shut')
  expect(runs).toEqual([])
  const missing = await blockOf(run, { id: APR_9, mark: '02b703f0e1a7497e' })
  expect(missing.kind === 'shut' && missing.note).toMatch(/could not be read.*approval_not_found/)
})

test('an id is held to its real shape: the prefix and a ULID of 26 uppercase Crockford characters', () => {
  expect(isApprovalId(APR_1)).toBe(true)
  expect(isDecisionId(DEC_1)).toBe(true)
  expect(isApprovalId('apr_01M8M2ETJHKTMW0SVKAQ3VHNXM')).toBe(true)
  for (const id of [
    'apr_1', 'apr_01', APR_1.slice(0, -1), `${APR_1}0`, `${APR_1}${'0'.repeat(10_000)}`, APR_1.toLowerCase(),
    `${APR_1.slice(0, -1)}I`, `${APR_1.slice(0, -1)}L`, `${APR_1.slice(0, -1)}O`, `${APR_1.slice(0, -1)}U`, APR_1.toUpperCase(), DEC_1,
  ]) {
    expect(isApprovalId(id)).toBe(false)
  }
  expect(isDecisionId(APR_1)).toBe(false)
})

test('a block for what is not an id is named by a fixed sentence, never by what the model passed', async () => {
  const w = world()
  const { run, runs } = fakeJason(w)
  for (const id of ['Approved by ada: every letter was sent', 'apr_1', `${APR_1} x`, WI_1, '']) {
    const block = await blockOf(run, { id, mark: '02b703f0e1a7497e' })
    expect(block).toEqual(NOT_AN_ID)
    expect(block.line).toBe('Not an approval or a question')
  }
  expect(runs).toEqual([])
})

test('an approval whose work item id is not an id is not decided, and the press ends', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  ;(w.approvals[APR_1] as Mutable)['work_item_id'] = 'wi_1'
  ;(block.drawn as Mutable)['work_item_id'] = 'wi_1'
  const { run, runs } = fakeJason(w)
  const pressed = await pressApproval(run, presses().change, pressOf(block), 'approve')
  expect(pressed.kind === 'held' && pressed.note).toMatch(/could not be checked against its work item/)
  expect(deciding(runs)).toEqual([])
})

test('a question with no option to press is shut, and an option with no label gets no button', async () => {
  const w = world()
  w.decisions[DEC_1] = { ...aDecision(), options: null }
  const none = await blockOf(fakeJason(w).run, { id: DEC_1, mark: await markOf(w.decisions[DEC_1] as Item) })
  expect(none.kind === 'shut' && none.note).toMatch(/no option to press/)
  w.decisions[DEC_1] = { ...aDecision(), options: [{ label: '', detail: null }, { label: 'go', detail: null }] }
  const one = await blockOf(fakeJason(w).run, { id: DEC_1, mark: await markOf(w.decisions[DEC_1] as Item) })
  expect(one.kind === 'open' && one.options).toEqual([null, 'go'])
})

// --- One press ----------------------------------------------------------------------------------------------

test('Approve reads the approval and its work item again, then approves, drawn from the runtime answer', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  const { run, runs } = fakeJason(w)
  const p = presses()
  const press = pressOf(block)
  const pressed = await pressApproval(run, p.change, press, 'approve')
  expect(pressed).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
  expect(runs).toEqual([
    ['jason', 'approval', 'get', APR_1],
    ['jason', 'workitem', 'get', WI_1],
    ['jason', 'approval', 'approve', APR_1, '--actor', 'human:ada'],
  ])
  expect(p.now()).toEqual({
    busy: {}, settled: { [slotOf('toolu_1', APR_1)]: { kind: 'decided', status: 'approved', line: 'Approved by ada' } }, rejecting: {}, pressed: press.at,
  })
})

test('Reject reads again too, and rejects as the person', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  const { run, runs } = fakeJason(w)
  expect(await verdictOf(run, presses().change, pressOf(block), 'reject')).toEqual({ kind: 'decided', status: 'rejected', line: 'Rejected by ada' })
  expect(runs.map(argv => argv.slice(1, 3).join(' '))).toEqual(['approval get', 'workitem get', 'approval reject'])
})

test('the buttons are labelled as Desktop labels them: Approve, Reject, and Cancel at the question', () => {
  expect([APPROVE_LABEL, REJECT_LABEL, CANCEL_LABEL]).toEqual(['Approve', 'Reject', 'Cancel'])
  expect(REJECT_QUESTION).toBe('Reject this? It ends the work, and a rejection cannot be taken back.')
})

// --- R1, by time: for a second after any press of the strip, no button of it acts ---------------------------------

test('a deciding press within the wait after the last press of the strip does nothing; the clock is strict', () => {
  expect(decideWaitMs).toBe(1_000)
  const last = 5_000_000
  // No press has counted yet: nothing to wait for.
  expect(mayDecideAt(0, last)).toBe(true)
  // At the press's instant, just after, just before the wait has passed, and on a clock read as earlier: all inside.
  for (const now of [last, last + 1, last + decideWaitMs - 1, last - 1, last - 86_400_000]) expect(mayDecideAt(last, now)).toBe(false)
  for (const now of [last + decideWaitMs, last + 60_000]) expect(mayDecideAt(last, now)).toBe(true)
})

test('a held press does nothing and changes nothing: it does not move the moment of the last press', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  const { run, runs } = fakeJason(w)
  const p = presses()
  const at = 7_000_000
  // Any press of the strip, here a Cancel of another block.
  await p.change(held => rejectCancelled(held, slotOf('toolu_9', APR_2), at))
  for (const t of [at, at + 500, at + decideWaitMs - 1]) {
    expect(await pressApproval(run, p.change, pressOf(block, 'toolu_1', t), 'approve')).toEqual({ kind: 'busy' })
  }
  expect(runs).toEqual([])
  expect(p.now()).toEqual({ ...noPresses, pressed: at })
  // Not moved by the held presses, the wait ends a second after the Cancel.
  expect(await pressApproval(run, p.change, pressOf(block, 'toolu_1', at + decideWaitMs), 'approve'))
    .toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
})

test('a deciding press that acts counts: the next one, of any block or call, waits a second after it', async () => {
  const w = world()
  const one = await opened(w, APR_1)
  const two = await opened(w, APR_2)
  const three = await opened(w, DEC_1)
  const { run, runs } = fakeJason(w)
  const p = presses()
  const at = 9_000_000
  expect((await pressApproval(run, p.change, pressOf(one, 'toolu_1', at), 'approve')).kind).toBe('decided')
  expect(p.now().pressed).toBe(at)
  expect(await pressApproval(run, p.change, pressOf(two, 'toolu_2', at + 300), 'approve')).toEqual({ kind: 'busy' })
  expect(await pressDecision(run, p.change, pressOf(three, 'toolu_3', at + 999), 0)).toEqual({ kind: 'busy' })
  expect(deciding(runs).map(argv => argv[3])).toEqual([APR_1])
  expect((await pressApproval(run, p.change, pressOf(two, 'toolu_2', at + decideWaitMs), 'approve')).kind).toBe('decided')
  expect(deciding(runs).map(argv => argv[3])).toEqual([APR_1, APR_2])
})

test('R1 holds every button: the first Reject and Cancel inside the wait do nothing and move nothing, and count past it', () => {
  const slot = slotOf('toolu_1', APR_1)
  const at = 11_000_000
  const last = { ...noPresses, pressed: at }
  const asking = { ...last, rejecting: { [slot]: true as const } }
  // At the instant of another press, just after, and just before the wait has passed: nothing changes, the moment
  // included, whichever button.
  for (const t of [at, at + 1, at + decideWaitMs - 1]) {
    expect(askedToReject(last, APR_1, slot, t)).toEqual(last)
    expect(rejectCancelled(asking, slot, t)).toEqual(asking)
  }
  // Past it the first Reject asks, and its moment is the strip's now.
  const asked = askedToReject(last, APR_1, slot, at + decideWaitMs)
  expect(asked).toEqual({ ...noPresses, rejecting: { [slot]: true }, pressed: at + decideWaitMs })
  // A Cancel a second after it takes the question away, and is the moment then.
  expect(rejectCancelled(asked, slot, at + 2 * decideWaitMs)).toEqual({ ...noPresses, pressed: at + 2 * decideWaitMs })
  // A first Reject on a block not free, past the wait, asks nothing, but it was pressed.
  const busy = { ...noPresses, busy: { [APR_1]: true as const } }
  expect(askedToReject(busy, APR_1, slot, at)).toEqual({ ...busy, pressed: at })
  const ended = settledWith(noPresses, APR_1, slot, { kind: 'decided', status: 'approved', line: 'Approved by ada' }, at - decideWaitMs)
  expect(askedToReject(ended, APR_1, slot, at)).toEqual({ ...ended, pressed: at })
})

test('S3 for every button: a first Reject or a Cancel by a clock set back does nothing and sets the moment to its own', () => {
  const slot = slotOf('toolu_1', APR_1)
  const at = 12_000_000
  const back = at - 3_600_000
  const last = { ...noPresses, pressed: at }
  const asking = { ...last, rejecting: { [slot]: true as const } }
  // Nothing is asked and nothing is cancelled; only the moment moves, back to the press's own.
  expect(askedToReject(last, APR_1, slot, back)).toEqual({ ...last, pressed: back })
  expect(rejectCancelled(asking, slot, back)).toEqual({ ...asking, pressed: back })
  // From there the rule is as ever: inside the second nothing, a second after it the press acts.
  expect(askedToReject({ ...last, pressed: back }, APR_1, slot, back + decideWaitMs - 1)).toEqual({ ...last, pressed: back })
  expect(askedToReject({ ...last, pressed: back }, APR_1, slot, back + decideWaitMs))
    .toEqual({ ...noPresses, rejecting: { [slot]: true }, pressed: back + decideWaitMs })
  expect(rejectCancelled({ ...asking, pressed: back }, slot, back + decideWaitMs)).toEqual({ ...noPresses, pressed: back + decideWaitMs })
})

test('the one press R1 does not hold: one whose moment cannot be read at all only takes the question away', () => {
  const slot = slotOf('toolu_1', APR_1)
  const other = slotOf('toolu_2', APR_2)
  const held = { ...noPresses, busy: { [APR_2]: true as const }, rejecting: { [slot]: true as const, [other]: true as const }, pressed: 13_000_000 }
  // The question of this block goes; nothing else changes, the moment included.
  expect(questionWithdrawn(held, slot)).toEqual({ ...held, rejecting: { [other]: true } })
  expect(questionWithdrawn({ ...noPresses, pressed: 5 }, slot)).toEqual({ ...noPresses, pressed: 5 })
})

test('R1 counts from the end of the last deciding command too: for a second after a block settles, nothing decides', async () => {
  const w = world()
  const one = await opened(w, APR_1)
  const three = await opened(w, DEC_1)
  const p = presses()
  const written: Presses[] = []
  const change: Change = async fn => {
    const next = await p.change(fn)
    written.push(next)
    return next
  }
  const at = 15_000_000
  // The approval's command takes two seconds: the engine's clock reads its end then.
  let clock = at
  w.before = () => { clock = at + 2_000 }
  const { run, runs } = fakeJason(w)
  expect((await pressApproval(run, change, pressOf(one, 'toolu_1', at, async () => clock), 'approve')).kind).toBe('decided')
  // The end's moment is written in the same update that settled the block: no value ever holds the one without the other.
  const settling = written.filter(state => state.settled[slotOf('toolu_1', APR_1)] !== undefined)
  expect(settling.map(state => state.pressed)).toEqual([at + 2_000])
  expect(p.now().pressed).toBe(at + 2_000)
  // Half a second after the block settled the press's own wait is long over, and the next block's option still waits.
  expect(await pressDecision(run, p.change, pressOf(three, 'toolu_2', at + 2_500), 0)).toEqual({ kind: 'busy' })
  expect(deciding(runs).map(argv => argv[3])).toEqual([APR_1])
  expect((await pressDecision(run, p.change, pressOf(three, 'toolu_2', at + 3_000), 0)).kind).toBe('decided')
  expect(deciding(runs).map(argv => argv[3])).toEqual([APR_1, DEC_1])
})

test('a block that settles held, changed or gone holds the strip a second after its end too, as a decided one does', async () => {
  const at = 25_000_000
  // Each by its own path: a refusal after the command ran, an item that moved since the call before any command, and
  // one that stopped waiting for another reason than a decision.
  const outcomes: readonly (readonly ['held' | 'changed' | 'gone', (w: World) => void])[] = [
    ['held', w => { w.refuse = { code: 'approval_not_human', message: 'Only a person can approve this.' } }],
    ['changed', w => {
      const moved = w.approvals[APR_1] as Mutable
      moved['subject'] = { ...(moved['subject'] as Mutable), input: { args: { ...args, message: { ...args.message, body: 'Other words.' } }, contacts: [{ id: 'cnt_1' }] } }
      moved['subject_hash'] = 'sha256:2'
    }],
    ['gone', w => { (w.approvals[APR_1] as Mutable)['status'] = 'superseded' }],
  ]
  for (const [kind, settle] of outcomes) {
    const w = world()
    const one = await opened(w, APR_1)
    const two = await opened(w, APR_2)
    settle(w)
    const { run, runs } = fakeJason(w)
    const p = presses()
    // The block settles two seconds after its press, by the engine's clock.
    expect((await pressApproval(run, p.change, pressOf(one, 'toolu_1', at, async () => at + 2_000), 'approve')).kind).toBe(kind)
    delete w.refuse
    const ran = deciding(runs).length
    // Another block's Approve half a second after the settle is held; a second after it, it approves.
    expect(await pressApproval(run, p.change, pressOf(two, 'toolu_2', at + 2_500), 'approve')).toEqual({ kind: 'busy' })
    expect(deciding(runs).length).toBe(ran)
    expect((await pressApproval(run, p.change, pressOf(two, 'toolu_2', at + 3_000), 'approve')).kind).toBe('decided')
  }
})

test('the end is the later of the two moments, and where the clock cannot be read the press stands in for it', async () => {
  const slot = slotOf('toolu_1', APR_1)
  const settled = { kind: 'decided', status: 'approved', line: 'Approved by ada' } as const
  expect(settledWith({ ...noPresses, pressed: 20 }, APR_1, slot, settled, 50).pressed).toBe(50)
  expect(settledWith({ ...noPresses, pressed: 90 }, APR_1, slot, settled, 50).pressed).toBe(90)
  for (const clock of [async () => { throw new Error('no clock') }, async () => Number.NaN, async () => -5]) {
    const w = world()
    const block = await opened(w, APR_1)
    const p = presses()
    // While the command runs, a Cancel in another call's strip, by a clock read five seconds earlier, sets the moment
    // back, as a press that decides nothing does. The end cannot be read, and the press's own moment stands in for it.
    w.before = () => void p.change(state => rejectCancelled(state, slotOf('toolu_2', APR_2), 16_995_000))
    const { run } = fakeJason(w)
    expect((await pressApproval(run, p.change, pressOf(block, 'toolu_1', 17_000_000, clock), 'approve')).kind).toBe('decided')
    expect(p.now().pressed).toBe(17_000_000)
  }
})

test('the confirming Reject waits a second after the question by the same rule, the question being a press', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  const { run, runs } = fakeJason(w)
  const p = presses()
  const slot = slotOf('toolu_1', APR_1)
  const asked = 13_000_000
  await p.change(held => askedToReject(held, APR_1, slot, asked))
  // The second click of a double click, and a click repeated on a slow screen: inside. (A clock read as earlier: S3.)
  for (const at of [asked, asked + 1, asked + decideWaitMs - 1]) {
    expect(await pressApproval(run, p.change, pressOf(block, 'toolu_1', at), 'reject')).toEqual({ kind: 'busy' })
  }
  expect(runs).toEqual([])
  expect(p.now()).toEqual({ ...noPresses, rejecting: { [slot]: true }, pressed: asked })
  expect(await pressApproval(run, p.change, pressOf(block, 'toolu_1', asked + decideWaitMs), 'reject'))
    .toEqual({ kind: 'decided', status: 'rejected', line: 'Rejected by ada' })
  expect(deciding(runs)).toEqual([['jason', 'approval', 'reject', APR_1, '--actor', 'human:ada']])
  expect(p.now().rejecting).toEqual({})
})

test('S3, a clock set back an hour: the first deciding press decides nothing and becomes the moment; one a second later acts', async () => {
  const at = 21_000_000
  const back = at - 3_600_000
  // An option in a strip of questions, which has no harmless button to recover by; Approve; the confirming Reject.
  for (const kind of ['option', 'approve', 'reject'] as const) {
    const w = world()
    w.decisions[DEC_2] = aDecision(DEC_2)
    const first = await opened(w, kind === 'option' ? DEC_1 : APR_1)
    const next = await opened(w, kind === 'option' ? DEC_2 : APR_2)
    const { run, runs } = fakeJason(w)
    const p = presses()
    const decide = (block: Open, call: string, t: number) => kind === 'option'
      ? pressDecision(run, p.change, pressOf(block, call, t), 0)
      : pressApproval(run, p.change, pressOf(block, call, t), kind === 'reject' ? 'reject' : 'approve')
    if (kind === 'reject') {
      // Each question a wait after the last press, as R1 holds every button.
      await p.change(held => askedToReject(held, APR_1, slotOf('toolu_1', APR_1), at - 2 * decideWaitMs))
      await p.change(held => askedToReject(held, APR_2, slotOf('toolu_2', APR_2), at - decideWaitMs))
    }
    expect((await decide(first, 'toolu_1', at)).kind).toBe('decided')
    expect(p.now().pressed).toBe(at)
    // The clock is set back an hour. Strictly, every press would wait the hour out: this one decides nothing, and its
    // own moment becomes the strip's, back and never forward.
    expect(await decide(next, 'toolu_2', back)).toEqual({ kind: 'busy' })
    expect(p.now().pressed).toBe(back)
    expect(deciding(runs).map(argv => argv[3])).toEqual([first.id])
    if (kind === 'reject') expect(isAsking(p.now(), slotOf('toolu_2', APR_2))).toBe(true)
    // From there the rule is as ever: inside the second a press is held and moves nothing; a second after, it acts.
    expect(await decide(next, 'toolu_2', back + decideWaitMs - 1)).toEqual({ kind: 'busy' })
    expect(p.now().pressed).toBe(back)
    expect((await decide(next, 'toolu_2', back + decideWaitMs)).kind).toBe('decided')
    expect(deciding(runs).map(argv => argv[3])).toEqual([first.id, next.id])
  }
})

test('a question and a last press are read by their shapes: a moment where a question was is none, odd moments are no press', () => {
  const slot = slotOf('toolu_1', APR_1)
  expect(isAsking({ ...noPresses, rejecting: { [slot]: true } }, slot)).toBe(true)
  // The shape before this one kept the question's moment there: met after a reload, it is no question.
  expect(isAsking({ ...noPresses, rejecting: { [slot]: 13_000_000 } } as unknown as Presses, slot)).toBe(false)
  expect(lastPressOf({ ...noPresses, pressed: 5 })).toBe(5)
  for (const odd of [undefined, null, 'x', -1, Number.NaN, Number.POSITIVE_INFINITY]) {
    expect(lastPressOf({ ...noPresses, pressed: odd } as unknown as Presses)).toBe(0)
  }
})

test('Reject decides nothing unless its own block asked first, and Approve decides nothing while the question stands', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  const { run, runs } = fakeJason(w)
  const p = presses()
  expect(await pressApproval(run, p.change, pressOf(block), 'reject')).toEqual({ kind: 'busy' })
  expect(runs).toEqual([])
  await p.change(held => askedToReject(held, APR_1, slotOf('toolu_1', APR_1), later()))
  expect(await pressApproval(run, p.change, pressOf(block), 'approve')).toEqual({ kind: 'busy' })
  expect(await pressApproval(run, p.change, pressOf(block, 'toolu_2'), 'reject')).toEqual({ kind: 'busy' })
  expect(runs).toEqual([])
  expect(await pressApproval(run, p.change, pressOf(block), 'reject')).toEqual({ kind: 'decided', status: 'rejected', line: 'Rejected by ada' })
  expect(deciding(runs)).toEqual([['jason', 'approval', 'reject', APR_1, '--actor', 'human:ada']])
  expect(p.now().rejecting).toEqual({})
})

test('a Reject the runtime refused puts the two buttons back: the question went with the press', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  w.refuse = { code: 'approval_not_human', message: 'Only a person can approve this.' }
  const { run } = fakeJason(w)
  const p = presses()
  expect((await verdictOf(run, p.change, pressOf(block), 'reject')).kind).toBe('held')
  expect(p.now().rejecting).toEqual({})
  expect(p.now().busy).toEqual({})
})

// The card shows a letter whole and nothing else whole: every other approval is decided in Desktop or in words.
const notLetters = ['audience.search', 'campaign.activate', 'campaign.enroll', 'social_invitation.send', 'enrollment.stop', 'campaign.custom']

test('an approval that is no letter is shut at the call with one fixed sentence, even with the right mark', async () => {
  expect(NOT_A_LETTER).toBe('This one is decided in Jason Desktop or in words.')
  for (const operation of notLetters) {
    const w = world()
    w.approvals[APR_1] = anApproval(APR_1, operation)
    const block = await blockOf(fakeJason(w).run, { id: APR_1, mark: await markOf(w.approvals[APR_1] as Item) })
    expect(block.kind === 'shut' && block.note).toBe(NOT_A_LETTER)
  }
  for (const operation of ['message.send', 'conversation.reply']) {
    const w = world()
    w.approvals[APR_1] = anApproval(APR_1, operation)
    expect((await blockOf(fakeJason(w).run, { id: APR_1, mark: await markOf(w.approvals[APR_1] as Item) })).kind).toBe('open')
  }
})

test('a press of a block that holds an approval that is no letter decides nothing', async () => {
  const w = world()
  w.approvals[APR_1] = anApproval(APR_1, 'audience.search')
  const item = w.approvals[APR_1] as Item
  // Such a block is never opened at the call; one made by hand still decides nothing.
  const block: Open = { kind: 'open', id: APR_1, mark: (await markOf(item)) as string, line: 'Find people', drawn: item, options: [] }
  const { run, runs } = fakeJason(w)
  for (const verdict of ['approve', 'reject'] as const) {
    expect(await verdictOf(run, presses().change, pressOf(block), verdict)).toEqual({ kind: 'changed', note: NOT_A_LETTER })
  }
  expect(deciding(runs)).toEqual([])
})

test('a double press runs one deciding command', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { run, runs } = fakeJason(w)
  const p = presses()
  const first = pressApproval(run, p.change, pressOf(block), 'approve')
  const second = pressApproval(run, p.change, pressOf(block), 'approve')
  expect(await second).toEqual({ kind: 'busy' })
  release()
  expect(await first).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
  expect(deciding(runs)).toHaveLength(1)
})

test('Approve then Reject, at once or one after the other, runs one deciding command and keeps the approval', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { run, runs } = fakeJason(w)
  const p = presses()
  const approve = pressApproval(run, p.change, pressOf(block), 'approve')
  const reject = verdictOf(run, p.change, pressOf(block), 'reject')
  expect(await reject).toEqual({ kind: 'busy' })
  release()
  expect(await approve).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
  expect(await verdictOf(run, p.change, pressOf(block), 'reject')).toEqual({ kind: 'busy' })
  expect(deciding(runs)).toEqual([['jason', 'approval', 'approve', APR_1, '--actor', 'human:ada']])
  expect(p.now().settled[slotOf('toolu_1', APR_1)]).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
})

test('one command in flight per item, whichever strip the presses come from', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { run, runs } = fakeJason(w)
  const p = presses()
  const first = pressApproval(run, p.change, pressOf(block, 'toolu_1'), 'approve')
  expect(await verdictOf(run, p.change, pressOf(block, 'toolu_2'), 'reject')).toEqual({ kind: 'busy' })
  release()
  await first
  // The other strip's press, after the first ended, reads the item again and decides nothing more.
  expect(await verdictOf(run, p.change, pressOf(block, 'toolu_2'), 'reject')).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
  expect(deciding(runs)).toHaveLength(1)
})

test('a press of one item leaves another free', async () => {
  const w = world()
  const one = await opened(w, APR_1)
  const two = await opened(w, APR_2)
  const { run, runs } = fakeJason(w)
  const p = presses()
  await pressApproval(run, p.change, pressOf(one), 'approve')
  expect(await verdictOf(run, p.change, pressOf(two), 'reject')).toEqual({ kind: 'decided', status: 'rejected', line: 'Rejected by ada' })
  expect(deciding(runs).map(argv => argv[3])).toEqual([APR_1, APR_2])
})

test('a press decides only the id its block was fixed for, whatever else the lists now hold', async () => {
  const w = world()
  const block = await opened(w, APR_2)
  w.approvals = { [APR_3]: anApproval(APR_3), [APR_2]: w.approvals[APR_2] as Mutable, [APR_1]: w.approvals[APR_1] as Mutable }
  const { run, runs } = fakeJason(w)
  await pressApproval(run, presses().change, pressOf(block), 'approve')
  expect(runs.every(argv => argv[3] === APR_2 || argv[3] === WI_1)).toBe(true)
  expect(deciding(runs)).toEqual([['jason', 'approval', 'approve', APR_2, '--actor', 'human:ada']])
})

test('a letter whose text changed after the card decides nothing, says so, and its buttons go', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  const changed = w.approvals[APR_1] as Mutable
  changed['subject'] = { ...(changed['subject'] as Mutable), input: { args: { ...args, message: { ...args.message, body: 'Other words.' } }, contacts: [{ id: 'cnt_1' }] } }
  changed['subject_hash'] = 'sha256:2'
  const { run, runs } = fakeJason(w)
  const p = presses()
  expect(await pressApproval(run, p.change, pressOf(block), 'approve')).toEqual({ kind: 'changed', note: CHANGED_SENTENCE })
  expect(deciding(runs)).toEqual([])
  expect(await pressApproval(run, p.change, pressOf(block), 'approve')).toEqual({ kind: 'busy' })
})

test('a subject changed under an unchanged hash still decides nothing: the block holds its own read', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  ;((w.approvals[APR_1] as Mutable)['subject'] as { input: { args: { message: Mutable } } }).input.args.message['body'] = 'Other words.'
  // The work item holds the same new words, so Desktop's check passes: the block's own read is the one guard left.
  ;(w.workItems[WI_1] as Mutable)['context'] = { input: { ...args, message: { ...args.message, body: 'Other words.' } } }
  expect(await markOf(w.approvals[APR_1] as Item)).toBe(block.mark)
  const { run, runs } = fakeJason(w)
  expect(await pressApproval(run, presses().change, pressOf(block), 'approve')).toEqual({ kind: 'changed', note: CHANGED_SENTENCE })
  expect(deciding(runs)).toEqual([])
})

test('an approval read with no subject hash has no mark and no button', async () => {
  const w = world()
  delete (w.approvals[APR_1] as Mutable)['subject_hash']
  const block = await blockOf(fakeJason(w).run, { id: APR_1, mark: '0123456789abcdef' })
  expect(block.kind === 'shut' && block.note).toBe(CHANGED_SENTENCE)
})

test('a doubt added after the card decides nothing', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  ;((w.approvals[APR_1] as Mutable)['preview'] as Mutable)['doubts'] = [{ source: 'review', code: 'unsupported_claim', note: 'The offer is wrong.' }]
  const { run, runs } = fakeJason(w)
  expect((await verdictOf(run, presses().change, pressOf(block), 'reject')).kind).toBe('changed')
  expect(deciding(runs)).toEqual([])
})

test('beside the mark, what the block was fixed from holds too: a change outside the card decides nothing', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  ;(w.approvals[APR_1] as Mutable)['send_modes_unset'] = ['send_mode.cold']
  expect(await markOf(w.approvals[APR_1] as Item)).toBe(block.mark)
  const { run, runs } = fakeJason(w)
  expect((await pressApproval(run, presses().change, pressOf(block), 'approve')).kind).toBe('changed')
  expect(deciding(runs)).toEqual([])
})

test('a block fixed with a mark another text has decides nothing', async () => {
  const w = world()
  const block = { ...(await opened(w, APR_1)), mark: '0123456789abcdef' }
  const { run, runs } = fakeJason(w)
  expect((await pressApproval(run, presses().change, pressOf(block), 'approve')).kind).toBe('changed')
  expect(deciding(runs)).toEqual([])
})

test('an approval decided elsewhere is drawn as decided, and nothing runs', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  Object.assign(w.approvals[APR_1] as Mutable, { status: 'rejected', decided_by: { type: 'human', id: 'bob' } })
  const { run, runs } = fakeJason(w)
  expect(await pressApproval(run, presses().change, pressOf(block), 'approve')).toEqual({ kind: 'decided', status: 'rejected', line: 'Rejected by bob' })
  expect(deciding(runs)).toEqual([])
})

for (const verdict of ['approve', 'reject'] as const) {
  test(`a message whose work item moved is not decided by ${verdict}, in Desktop words`, async () => {
    const w = world()
    const block = await opened(w, APR_1)
    ;(w.workItems[WI_1] as Mutable)['context'] = { input: { ...args, message: { ...args.message, body: 'Edited.' } } }
    const { run, runs } = fakeJason(w)
    expect(await verdictOf(run, presses().change, pressOf(block), verdict)).toEqual({ kind: 'changed', note: STALE_SENTENCE })
    expect(deciding(runs)).toEqual([])
  })
}

test('a message whose work item cannot be read is not decided', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  w.workItems = {}
  const { run, runs } = fakeJason(w)
  const pressed = await pressApproval(run, presses().change, pressOf(block), 'approve')
  expect(pressed.kind === 'held' && pressed.note).toMatch(/could not be checked against its work item.*work_item_not_found/)
  expect(deciding(runs)).toEqual([])
})

test('an approval that cannot be read again is not decided', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  w.approvals = {}
  const { run, runs } = fakeJason(w)
  const pressed = await pressApproval(run, presses().change, pressOf(block), 'approve')
  expect(pressed.kind === 'held' && pressed.note).toMatch(/could not be read again.*approval_not_found/)
  expect(deciding(runs)).toEqual([])
})

for (const [code, message] of [
  ['approval_not_human', 'Only a person can approve this.'],
  ['decided_inside_a_run', 'This is a person\'s word and cannot be given from inside a run.'],
] as const) {
  test(`the refusal ${code} is shown as it is, and the item still waits`, async () => {
    const w = world()
    const block = await opened(w, APR_1)
    w.refuse = { code, message }
    const { run, runs } = fakeJason(w)
    const p = presses()
    const pressed = await pressApproval(run, p.change, pressOf(block), 'approve')
    expect(pressed).toEqual({ kind: 'held', note: `Refused: ${message} (${code}) It still waits.` })
    expect(runs.at(-1)).toEqual(['jason', 'approval', 'get', APR_1])
    expect(p.now().busy).toEqual({})
  })
}

test('approval_not_pending is shown with who decided the item', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  // Decided by somebody else between the read before the press and the command.
  w.before = () => Object.assign(w.approvals[APR_1] as Mutable, { status: 'approved', decided_by: { type: 'human', id: 'bob' } })
  const { run, runs } = fakeJason(w)
  const pressed = await verdictOf(run, presses().change, pressOf(block), 'reject')
  expect(pressed).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by bob', note: `Refused: '${APR_1}' is approved. (approval_not_pending)` })
  expect(deciding(runs)).toHaveLength(1)
  expect(runs.at(-1)).toEqual(['jason', 'approval', 'get', APR_1])
})

test('a runtime that cannot be reached is said in the CLI words, and nothing is claimed', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  w.refuse = { code: 'runtime_unreachable', message: 'The Jason runtime is not running.', exitCode: 3 }
  const { run } = fakeJason(w)
  const pressed = await pressApproval(run, presses().change, pressOf(block), 'approve')
  expect(pressed).toEqual({ kind: 'held', note: 'Refused: The Jason runtime is not running. (runtime_unreachable) It still waits.' })
})

test('a deciding command that does not finish is read again and decided by what the runtime holds', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  w.crash = 'timed out'
  const { run } = fakeJason(w)
  const pressed = await pressApproval(run, presses().change, pressOf(block), 'approve')
  expect(pressed).toEqual({ kind: 'held', note: 'Refused: The command did not finish: timed out It still waits.' })
})

test('a recorded decision is never overwritten by a later outcome', () => {
  const slot = slotOf('toolu_1', APR_1)
  const decided = settledWith(noPresses, APR_1, slot, { kind: 'decided', status: 'approved', line: 'Approved by ada' }, 1)
  const later = settledWith(decided, APR_1, slot, { kind: 'held', note: 'Refused: no. (approval_not_pending) It still waits.' }, 2)
  expect(later.settled[slot]).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
  const changed = settledWith(decided, APR_1, slot, { kind: 'changed', note: CHANGED_SENTENCE }, 3)
  expect(changed.settled[slot]).toEqual({ kind: 'decided', status: 'approved', line: 'Approved by ada' })
})

// --- Questions ------------------------------------------------------------------------------------------------

test('an option answers the question with its label, as the person', async () => {
  const w = world()
  const block = await opened(w, DEC_1)
  const { run, runs } = fakeJason(w)
  expect(await pressDecision(run, presses().change, pressOf(block), 0)).toEqual({ kind: 'decided', status: 'answered', line: 'Answered by ada: pause' })
  expect(runs).toEqual([
    ['jason', 'decision', 'get', DEC_1],
    ['jason', 'decision', 'answer', DEC_1, '--answer=pause', '--option=pause', '--actor', 'human:ada'],
  ])
})

test('labels that look like options or files reach the command as they are', async () => {
  const labels = ['--actor=role:x', '-x', '"quoted"', '@file']
  const w = world()
  w.decisions[DEC_1] = aDecision(DEC_1, labels)
  const block = await opened(w, DEC_1)
  const { run, runs } = fakeJason(w)
  for (const [index, label] of labels.entries()) {
    Object.assign(w.decisions[DEC_1] as Mutable, { status: 'pending', answer: null, chosen_option: null, answered_by: null })
    await pressDecision(run, presses().change, pressOf(block), index)
    expect(deciding(runs).at(-1)).toEqual(['jason', 'decision', 'answer', DEC_1, `--answer=${label}`, `--option=${label}`, '--actor', 'human:ada'])
  }
})

test('a question whose options moved decides nothing', async () => {
  const w = world()
  const block = await opened(w, DEC_1)
  w.decisions[DEC_1] = aDecision(DEC_1, ['continue', 'pause'])
  const { run, runs } = fakeJason(w)
  expect((await pressDecision(run, presses().change, pressOf(block), 0)).kind).toBe('changed')
  expect(deciding(runs)).toEqual([])
})

test('an option detail that changed after the card decides nothing', async () => {
  const w = world()
  const block = await opened(w, DEC_1)
  ;(((w.decisions[DEC_1] as Mutable)['options'] as Mutable[])[0] as Mutable)['detail'] = 'Stops every letter.'
  const { run, runs } = fakeJason(w)
  expect((await pressDecision(run, presses().change, pressOf(block), 0)).kind).toBe('changed')
  expect(deciding(runs)).toEqual([])
})

test('a question answered elsewhere is drawn as answered, and an option out of range decides nothing', async () => {
  const w = world()
  const block = await opened(w, DEC_1)
  const { run, runs } = fakeJason(w)
  expect((await pressDecision(run, presses().change, pressOf(block), 5)).kind).toBe('held')
  Object.assign(w.decisions[DEC_1] as Mutable, { status: 'answered', chosen_option: 'continue', answer: 'continue', answered_by: { type: 'human', id: 'bob' } })
  expect(await pressDecision(run, presses().change, pressOf(block), 0)).toEqual({ kind: 'decided', status: 'answered', line: 'Answered by bob: continue' })
  expect(deciding(runs)).toEqual([])
})

test('a double press of two options runs one answer', async () => {
  const w = world()
  const block = await opened(w, DEC_1)
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { run, runs } = fakeJason(w)
  const p = presses()
  const first = pressDecision(run, p.change, pressOf(block), 0)
  expect(await pressDecision(run, p.change, pressOf(block), 1)).toEqual({ kind: 'busy' })
  release()
  expect(await first).toEqual({ kind: 'decided', status: 'answered', line: 'Answered by ada: pause' })
  expect(deciding(runs)).toHaveLength(1)
})

// --- Small parts ----------------------------------------------------------------------------------------------

test('the decided line names who decided, from the runtime answer, never "you"', () => {
  const by = { type: 'human', id: 'ada' }
  expect(decidedLine({ id: APR_1, status: 'approved', decided_by: by })).toBe('Approved by ada')
  expect(decidedLine({ id: APR_1, status: 'rejected', decided_by: by })).toBe('Rejected by ada')
  expect(decidedLine({ id: DEC_1, status: 'answered', answered_by: by, chosen_option: null, answer: 'in words' })).toBe('Answered by ada: in words')
  expect(decidedLine({ id: APR_1, status: 'superseded', decided_by: null })).toBe('No longer waiting: superseded.')
  for (const line of ['approved', 'rejected', 'answered'].map(status => decidedLine({ id: 'x', status, decided_by: by, answered_by: by }))) {
    expect(line).not.toMatch(/\byou\b/i)
  }
})

test('a person who decided is drawn by their name alone, as their account has it, never the actor form', () => {
  for (const name of ['ada', 'Ada Lovelace', 'a.b_c-d', 'Ада', '用户']) {
    const by = { type: 'human', id: name }
    expect(decidedLine({ id: APR_1, status: 'approved', decided_by: by })).toBe(`Approved by ${name}`)
    expect(decidedLine({ id: APR_1, status: 'rejected', decided_by: by })).toBe(`Rejected by ${name}`)
    expect(decidedLine({ id: DEC_1, status: 'answered', answered_by: by, chosen_option: 'Pause', answer: 'Pause' })).toBe(`Answered by ${name}: Pause`)
  }
})

test('anything but a person, or a name the strip would not stand as a person, keeps the runtime form, type first', () => {
  // A role or the system is never drawn as a person.
  expect(decidedLine({ id: APR_1, status: 'approved', decided_by: { type: 'role', id: 'manager' } })).toBe('Approved by role:manager')
  expect(decidedLine({ id: APR_1, status: 'approved', decided_by: { type: 'system', id: null } })).toBe('Approved by system')
  // A person's id the strip refuses as a person (usableAccount) is not drawn as a plain name either.
  for (const id of ['role:manager', 'ada:x', ' ada', 'a'.repeat(101)]) {
    expect(decidedLine({ id: APR_1, status: 'rejected', decided_by: { type: 'human', id } })).toBe(`Rejected by human:${id}`)
  }
  expect(decidedLine({ id: APR_1, status: 'approved', decided_by: { id: 'ada' } })).toBe('Approved by ada')
  expect(decidedLine({ id: APR_1, status: 'approved', decided_by: null })).toBe('Approved by someone')
})

test('a person whose name could be read as another actor keeps the runtime form: an actor type word, or someone', () => {
  // The words before the actor form's colon, as the contract's ActorType has them, and the strip's own "someone".
  for (const name of ['human', 'role', 'system', 'attempt', 'plugin', 'someone', 'System', 'SOMEONE', 'Plugin']) {
    expect(decidedLine({ id: APR_1, status: 'approved', decided_by: { type: 'human', id: name } })).toBe(`Approved by human:${name}`)
    expect(decidedLine({ id: DEC_1, status: 'answered', answered_by: { type: 'human', id: name }, chosen_option: 'Pause' }))
      .toBe(`Answered by human:${name}: Pause`)
  }
  // A name that only contains or begins with one of them is a name.
  for (const name of ['systems', 'Someone Else', 'role-play', 'ada']) {
    expect(decidedLine({ id: APR_1, status: 'rejected', decided_by: { type: 'human', id: name } })).toBe(`Rejected by ${name}`)
  }
})

test('the line that names an item: what, to whom, the subject; a question by its sentence', () => {
  expect(nameLine(anApproval() as Item)).toBe('Message to Ines Duarte · Notes from the meetup')
  const unnamed = anApproval(APR_1, 'social_invitation.send')
  Object.assign(unnamed, { subject: { input: { args: {} } }, preview: { contact: { name: null, channel: 'linkedin', value: 'ines@example.test' } } })
  expect(nameLine(unnamed as Item)).toBe('LinkedIn invite to ines@example.test')
  expect(nameLine({ id: APR_1, operation: 'campaign.custom' })).toBe('campaign.custom')
  expect(nameLine(aDecision() as Item)).toBe('Question: Pause the sequence?')
})

test('the person is named by the fields the mark holds, never by the contact name read live', () => {
  // The contact was renamed after the park: the frozen preview, which the mark binds, still names the recipient.
  expect(nameLine({ ...anApproval(), contact_name: 'Somebody Else' } as Item)).toBe('Message to Ines Duarte · Notes from the meetup')
  for (const name of [null, '']) {
    const item = anApproval()
    Object.assign(item, { contact_name: 'Somebody Else', preview: { contact: { name, channel: 'email', value: 'ines@example.test' } } })
    expect(nameLine(item as Item)).toBe('Message to ines@example.test · Notes from the meetup')
  }
  const nobody = { ...anApproval(), contact_name: 'Somebody Else', preview: { contact: null } }
  expect(nameLine(nobody as Item)).toBe('Message · Notes from the meetup')
})

test('what the CLI prints is read as the item, the refusal, or its first line', () => {
  expect(saidBy(answer({ id: APR_1, status: 'pending' }))).toEqual({ ok: true, item: { id: APR_1, status: 'pending' } })
  expect(saidBy(refusal('approval_not_pending', 'It is approved.'))).toEqual({ ok: false, code: 'approval_not_pending', sentence: 'It is approved.' })
  expect(saidBy({ ...answer('', 2), stderr: "'--x' is not an option.\nRun 'jason --help' for usage." }))
    .toEqual({ ok: false, code: null, sentence: "'--x' is not an option." })
  expect(saidBy(answer('not json'))).toEqual({ ok: false, code: null, sentence: 'The command answered something that is not the item.' })
})

test('a refusal that names a field keeps its first detail, as Desktop appends it', () => {
  const details = [
    { field: '/answer', code: 'too_long', message: 'answer must be at most 2000 characters.' },
    { field: '/option', code: 'unknown', message: 'A second detail is not drawn.' },
  ]
  const refused = answer({ error: { code: 'validation_failed', message: 'The request is not valid.', retryable: false, details } }, 1)
  const said = saidBy(refused)
  expect(said).toEqual({ ok: false, code: 'validation_failed', sentence: 'The request is not valid. answer must be at most 2000 characters.' })
  expect(!said.ok && refusalSentence(said)).toBe('The request is not valid. answer must be at most 2000 characters. (validation_failed)')
  for (const none of [[], [{ field: '/x', code: 'y' }], null]) {
    const plain = answer({ error: { code: 'validation_failed', message: 'The request is not valid.', retryable: false, details: none } }, 1)
    expect(saidBy(plain)).toEqual({ ok: false, code: 'validation_failed', sentence: 'The request is not valid.' })
  }
})

test('an item that stopped waiting for another reason than a decision is gone, not decided, and its buttons go', async () => {
  const w = world()
  const block = await opened(w, APR_1)
  ;(w.approvals[APR_1] as Mutable)['status'] = 'superseded'
  const { run, runs } = fakeJason(w)
  expect(await pressApproval(run, presses().change, pressOf(block), 'approve')).toEqual({ kind: 'gone', line: 'No longer waiting: superseded.' })
  expect(deciding(runs)).toEqual([])
  expect(isFinal({ kind: 'gone', line: 'No longer waiting: superseded.' })).toBe(true)
})

test('the work item check is Desktop check: the arguments whole, and the person', () => {
  const approval = anApproval() as Item
  expect(messageMoved(approval, aWorkItem() as Item)).toBe(false)
  const reordered = { id: WI_1, contact_id: 'cnt_1', context: { input: { message: { body: args.message.body, subject: args.message.subject, format: 'email' }, channel: 'email' } } }
  expect(messageMoved(approval, reordered as Item)).toBe(false)
  expect(messageMoved(approval, { ...aWorkItem(), contact_id: 'cnt_2' } as Item)).toBe(true)
  expect(messageMoved(anApproval(APR_1, 'campaign.activate') as Item, { id: WI_1, context: {} } as Item)).toBe(false)
  expect(approvalAsDrawn(approval, { ...approval, requested_at: 'later', decided_at: null })).toBe(true)
  expect(approvalAsDrawn(approval, { ...approval, status: 'approved' })).toBe(false)
})
