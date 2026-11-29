import { expect, test } from 'claude-code/testing'
import type { ProcessRunResult } from 'claude-code'

import {
  accountOf, answerArgv, approvalAsDrawn, closingSentence, decidedLine, decidingAccount, isDecidingArgv,
  isLaunchedRun, messageMoved, noPresses, pressApproval, pressDecision, saidBy, settledWith, STALE_SENTENCE,
  usableAccount, verdictArgv,
} from './needs-you-decide'
import type { Change, Item, Presses, Reach } from './needs-you-decide'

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

const answer = (stdout: unknown, exitCode = 0): ProcessRunResult => ({
  exitCode,
  stdout: typeof stdout === 'string' ? stdout : JSON.stringify(stdout),
  stderr: '',
  isStdoutTruncated: false,
  isStderrTruncated: false,
})
const refusal = (code: string, message: string, exitCode = 1) => answer({ error: { code, message, retryable: false } }, exitCode)
const copy = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T
const valueOf = (argv: readonly string[], name: string): string | undefined =>
  argv.find(word => word.startsWith(`${name}=`))?.slice(name.length + 1)
const actorOf = (argv: readonly string[]): { type: string; id: string } => {
  const actor = argv[argv.indexOf('--actor') + 1] ?? ''
  return { type: actor.slice(0, actor.indexOf(':')), id: actor.slice(actor.indexOf(':') + 1) }
}

type Platform = 'windows' | 'linux' | 'macos' | 'wsl'
type Surface = 'terminal' | 'desktop' | 'vscode' | 'mobile'
type Setting = { world?: World; env?: Readonly<Record<string, string>>; platform?: Platform; surfaces?: readonly Surface[] }

/** The engine as deciding reaches it: the fake CLI, the environment, and where the session draws. */
function fakeJason(setting: World | Setting): { reach: Reach; runs: string[][] } {
  const given: Setting = 'approvals' in setting ? { world: setting } : setting
  const world: World = given.world ?? { approvals: {}, decisions: {}, workItems: {} }
  const env = given.env ?? { USER: 'ada' }
  const runs: string[][] = []
  const jason = async (argv: string[]): Promise<{ value: ProcessRunResult }> => {
    const [program, noun, verb, id = ''] = argv
    if (program !== 'jason') return { value: answer('', 127) }
    if (noun === 'approval' && verb === 'get') {
      const found = world.approvals[id]
      return { value: found ? answer(found) : refusal('approval_not_found', `Approval '${id}' was not found.`) }
    }
    if (noun === 'decision' && verb === 'get') {
      const found = world.decisions[id]
      return { value: found ? answer(found) : refusal('decision_not_found', `Decision '${id}' was not found.`) }
    }
    if (noun === 'workitem' && verb === 'get') {
      const found = world.workItems[id]
      return { value: found ? answer(found) : refusal('work_item_not_found', `Work item '${id}' was not found.`) }
    }
    if (isDecidingArgv(argv)) {
      await world.hold
      world.before?.()
      if (world.crash !== undefined) throw new Error(world.crash)
      if (world.refuse) return { value: refusal(world.refuse.code, world.refuse.message, world.refuse.exitCode) }
      const item = noun === 'approval' ? world.approvals[id] : world.decisions[id]
      if (!item) return { value: refusal('not_found', `'${id}' was not found.`) }
      if (item['status'] !== 'pending') {
        return { value: refusal(noun === 'approval' ? 'approval_not_pending' : 'decision_not_pending', `'${id}' is ${String(item['status'])}.`, 1) }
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
      return { value: answer(item) }
    }
    return { value: answer('', 2) }
  }
  const reach: Reach = {
    process: {
      run: async argv => {
        runs.push([...argv])
        return (await jason([...argv])).value
      },
    },
    env: { get: async name => env[name] },
    session: { info: async () => ({ platform: given.platform ?? 'linux' }), surfaces: async () => given.surfaces ?? [] },
  }
  return { reach, runs }
}

const args = { channel: 'email', message: { format: 'email', subject: 'Notes from the meetup', body: 'Hi Ines, thanks for the talk.' } }
const anApproval = (id = 'apr_1', operation = 'message.send'): Mutable => ({
  id, work_item_id: 'wi_1', campaign_id: 'cmp_1', operation, status: 'pending', reason: 'approval_required',
  subject_hash: 'sha256:1',
  subject: { input: { args: copy(args), contacts: [{ id: 'cnt_1' }] }, operation, plugin: 'reply', work_item: 'wi_1' },
  preview: { summary: 'Send ines@example.test a message by email' },
  plugin_id: 'reply', requested_at: '2026-10-16T09:00:00.000Z', decided_at: null, decided_by: null,
  campaign_name: 'Spring launch', contact_name: 'Ines Duarte', send_modes_unset: [],
})
const aWorkItem = (): Mutable => ({ id: 'wi_1', contact_id: 'cnt_1', context: { input: copy(args) } })
const aDecision = (id = 'dec_1', labels: readonly string[] = ['pause', 'continue']): Mutable => ({
  id, campaign_id: 'cmp_1', work_item_id: 'wi_2', status: 'pending', question: 'Pause the sequence?',
  options: labels.map(label => ({ label, detail: null })), references: null, raised_at: '2026-10-16T09:00:00.000Z',
  answer: null, chosen_option: null, answered_at: null, answered_by: null, campaign_name: 'Spring launch',
  contact_name: 'Tomas Berg', thread: null,
})
const world = (): World => ({
  approvals: { apr_1: anApproval('apr_1'), apr_2: anApproval('apr_2') },
  decisions: { dec_1: aDecision() },
  workItems: { wi_1: aWorkItem() },
})
const drawnOf = (w: World, id: string): Item => copy((w.approvals[id] ?? w.decisions[id]) as Item)

function presses(): { change: Change; now: () => Presses } {
  let held: Presses = noPresses
  return { change: async fn => (held = fn(held)), now: () => held }
}

const deciding = (runs: readonly string[][]) => runs.filter(isDecidingArgv)

// --- The commands ---------------------------------------------------------------------------------------------

test('Approve and Reject stand for the commands Desktop runs, as the person, with no reason', () => {
  expect(verdictArgv('apr_01K5', 'approve', 'ada')).toEqual(['jason', 'approval', 'approve', 'apr_01K5', '--actor', 'human:ada'])
  expect(verdictArgv('apr_01K5', 'reject', 'Ada Lovelace')).toEqual(['jason', 'approval', 'reject', 'apr_01K5', '--actor', 'human:Ada Lovelace'])
  expect(answerArgv('dec_01K5', 'pause', 'ada'))
    .toEqual(['jason', 'decision', 'answer', 'dec_01K5', '--answer=pause', '--option=pause', '--actor', 'human:ada'])
  for (const argv of [verdictArgv('apr_1', 'approve', 'ada'), verdictArgv('apr_1', 'reject', 'ada'), answerArgv('dec_1', 'x', 'ada')]) {
    expect(argv.some(word => word.startsWith('--reason'))).toBe(false)
  }
})

test('an option travels as its exact label in one word, whatever letters it holds', () => {
  for (const label of ['--actor=role:x', '-x', '--', '"quoted" and \'single\'', '@file', '@C:\\words.txt', 'a=b:c', ' spaced ', 'line\nbreak']) {
    const argv = answerArgv('dec_1', label, 'ada')
    expect(argv).toHaveLength(8)
    expect(argv[4]).toBe(`--answer=${label}`)
    expect(argv[5]).toBe(`--option=${label}`)
    expect(argv.slice(6)).toEqual(['--actor', 'human:ada'])
  }
})

test('no command is built for an identifier or an account the card does not hold to its rule', () => {
  expect(() => verdictArgv('--actor=role:x', 'approve', 'ada')).toThrow()
  expect(() => verdictArgv('dec_1', 'approve', 'ada')).toThrow()
  expect(() => answerArgv('apr_1', 'x', 'ada')).toThrow()
  expect(() => verdictArgv('apr_1', 'approve', '')).toThrow()
  expect(() => verdictArgv('apr_1', 'approve', 'role:x')).toThrow()
  expect(() => answerArgv('dec_1', '', 'ada')).toThrow()
})

// --- Who presses, and where -----------------------------------------------------------------------------------

test('an account stands as the system gives it, or not at all', () => {
  for (const name of ['ada', 'Ada Lovelace', 'a.b_c-d', 'Ада', '用户']) expect(usableAccount(name)).toBe(true)
  for (const name of ['', ' ada', 'ada ', 'ada:x', 'ada"', "o'neil", 'a\\b', 'a'.repeat(101), undefined, 7]) {
    expect(usableAccount(name)).toBe(false)
  }
})

const reachOf = (setting: Setting): Reach => fakeJason(setting).reach

test('the account is USERNAME on Windows and USER elsewhere', async () => {
  const env = { USERNAME: 'ada', USER: 'bob' }
  expect(await accountOf(reachOf({ env, platform: 'windows' }))).toBe('ada')
  for (const platform of ['linux', 'macos', 'wsl'] as const) expect(await accountOf(reachOf({ env, platform }))).toBe('bob')
})

test('no usable account, no account', async () => {
  expect(await accountOf(reachOf({ env: { USERNAME: 'ada:role', USER: 'bob' }, platform: 'windows' }))).toBeNull()
  expect(await accountOf(reachOf({ env: {}, platform: 'linux' }))).toBeNull()
})

test('deciding buttons are for Desktop and the terminal, outside a launched run, with an account', async () => {
  const reach = reachOf({ env: { USER: 'ada' } })
  expect(await isLaunchedRun(reach)).toBe(false)
  expect(await decidingAccount(reach, 'desktop')).toBe('ada')
  expect(await decidingAccount(reach, 'terminal')).toBe('ada')
  expect(await decidingAccount(reach, 'vscode')).toBeNull()
  expect(await decidingAccount(reach, 'mobile')).toBeNull()
  expect(await decidingAccount(reachOf({ env: { USER: ' ada' } }), 'desktop')).toBeNull()
})

for (const mark of ['JASON_ATTEMPT_ID', 'JASON_CONFINED', 'JASON_CHAT_TURN'] as const) {
  test(`no deciding button where ${mark} names a run`, async () => {
    const reach = reachOf({ env: { USER: 'ada', [mark]: '1' }, surfaces: ['terminal'] })
    expect(await isLaunchedRun(reach)).toBe(true)
    expect(await decidingAccount(reach, 'desktop')).toBeNull()
    expect(await decidingAccount(reach, 'terminal')).toBeNull()
    expect(await closingSentence(reach)).toMatch(/draws no buttons/)
  })
}

test('the closing sentence names buttons only where they are drawn', async () => {
  const sentence = (surfaces: readonly Surface[]) => closingSentence(reachOf({ env: { USER: 'ada' }, surfaces }))
  expect(await sentence([])).toMatch(/draws no buttons.*in words/)
  expect(await sentence(['vscode'])).toMatch(/draws no buttons.*in words/)
  expect(await sentence(['mobile'])).toMatch(/draws no buttons/)
  expect(await sentence(['terminal'])).toMatch(/with the card's buttons \(in terminal\)/)
  const both = await sentence(['terminal', 'mobile'])
  expect(both).toMatch(/with the card's buttons \(in terminal\)/)
  expect(both).toMatch(/On mobile the card has no buttons/)
  for (const each of [[], ['terminal'], ['desktop', 'vscode']] as const) expect(await sentence(each)).toMatch(/You decide none of them/)
})

test('with an unusable account the closing sentence names no buttons', async () => {
  expect(await closingSentence(reachOf({ env: {}, surfaces: ['desktop'] }))).toMatch(/draws no buttons/)
})

// --- One press ----------------------------------------------------------------------------------------------

test('Approve reads the approval and its work item again, then approves, drawn from the runtime answer', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const p = presses()
  const pressed = await pressApproval(reach, p.change, drawnOf(w, 'apr_1'), 'approve', 'ada')
  expect(pressed).toEqual({ kind: 'decided', line: 'Approved by ada' })
  expect(runs).toEqual([
    ['jason', 'approval', 'get', 'apr_1'],
    ['jason', 'workitem', 'get', 'wi_1'],
    ['jason', 'approval', 'approve', 'apr_1', '--actor', 'human:ada'],
  ])
  expect(p.now()).toEqual({ busy: {}, settled: { apr_1: { kind: 'decided', line: 'Approved by ada' } } })
})

test('Reject reads again too, and rejects as the person', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const pressed = await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), 'reject', 'ada')
  expect(pressed).toEqual({ kind: 'decided', line: 'Rejected by ada' })
  expect(runs.map(argv => argv.slice(1, 3).join(' '))).toEqual(['approval get', 'workitem get', 'approval reject'])
})

test('an approval that is no message is decided without a work item read', async () => {
  const w = world()
  w.approvals['apr_1'] = anApproval('apr_1', 'campaign.activate')
  const { reach, runs } = fakeJason(w)
  expect(await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), 'approve', 'ada')).toEqual({ kind: 'decided', line: 'Approved by ada' })
  expect(runs.map(argv => argv.slice(1, 3).join(' '))).toEqual(['approval get', 'approval approve'])
})

test('a double press runs one deciding command', async () => {
  const w = world()
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { reach, runs } = fakeJason(w)
  const p = presses()
  const drawn = drawnOf(w, 'apr_1')
  const first = pressApproval(reach, p.change, drawn, 'approve', 'ada')
  const second = pressApproval(reach, p.change, drawn, 'approve', 'ada')
  expect(await second).toEqual({ kind: 'busy' })
  release()
  expect(await first).toEqual({ kind: 'decided', line: 'Approved by ada' })
  expect(deciding(runs)).toHaveLength(1)
})

test('Approve then Reject, at once or one after the other, runs one deciding command and keeps the approval', async () => {
  const w = world()
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { reach, runs } = fakeJason(w)
  const p = presses()
  const drawn = drawnOf(w, 'apr_1')
  const approve = pressApproval(reach, p.change, drawn, 'approve', 'ada')
  const reject = pressApproval(reach, p.change, drawn, 'reject', 'ada')
  expect(await reject).toEqual({ kind: 'busy' })
  release()
  expect(await approve).toEqual({ kind: 'decided', line: 'Approved by ada' })
  expect(await pressApproval(reach, p.change, drawn, 'reject', 'ada')).toEqual({ kind: 'busy' })
  expect(deciding(runs)).toEqual([['jason', 'approval', 'approve', 'apr_1', '--actor', 'human:ada']])
  expect(p.now().settled['apr_1']).toEqual({ kind: 'decided', line: 'Approved by ada' })
})

test('a press of one item leaves another free', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const p = presses()
  await pressApproval(reach, p.change, drawnOf(w, 'apr_1'), 'approve', 'ada')
  expect(await pressApproval(reach, p.change, drawnOf(w, 'apr_2'), 'reject', 'ada')).toEqual({ kind: 'decided', line: 'Rejected by ada' })
  expect(deciding(runs).map(argv => argv[3])).toEqual(['apr_1', 'apr_2'])
})

test('a press decides only the id it was given, whatever else the lists now hold', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const drawn = drawnOf(w, 'apr_2')
  w.approvals = { apr_3: anApproval('apr_3'), apr_2: w.approvals['apr_2'] as Mutable, apr_1: w.approvals['apr_1'] as Mutable }
  await pressApproval(reach, presses().change, drawn, 'approve', 'ada')
  expect(runs.every(argv => argv[3] === 'apr_2' || argv[3] === 'wi_1')).toBe(true)
  expect(deciding(runs)).toEqual([['jason', 'approval', 'approve', 'apr_2', '--actor', 'human:ada']])
})

test('an approval changed since it was drawn decides nothing and is drawn again', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const drawn = drawnOf(w, 'apr_1')
  const changed = w.approvals['apr_1'] as Mutable
  changed['subject'] = { ...(changed['subject'] as Mutable), input: { args: { ...args, message: { ...args.message, body: 'Other words.' } }, contacts: [{ id: 'cnt_1' }] } }
  const pressed = await pressApproval(reach, presses().change, drawn, 'approve', 'ada')
  expect(pressed.kind).toBe('redraw')
  expect(pressed.kind === 'redraw' && pressed.fresh['subject']).toEqual(changed['subject'])
  expect(deciding(runs)).toEqual([])
})

test('a preview or doubt that moved since the draw decides nothing', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const drawn = drawnOf(w, 'apr_1')
  ;(w.approvals['apr_1'] as Mutable)['preview'] = { summary: 'Send ines@example.test a message by email', doubts: ['The offer is wrong.'] }
  expect((await pressApproval(reach, presses().change, drawn, 'reject', 'ada')).kind).toBe('redraw')
  expect(deciding(runs)).toEqual([])
})

test('an approval decided elsewhere is drawn as decided, and nothing runs', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const drawn = drawnOf(w, 'apr_1')
  Object.assign(w.approvals['apr_1'] as Mutable, { status: 'rejected', decided_by: { type: 'human', id: 'bob' } })
  expect(await pressApproval(reach, presses().change, drawn, 'approve', 'ada')).toEqual({ kind: 'decided', line: 'Rejected by bob' })
  expect(deciding(runs)).toEqual([])
})

for (const verdict of ['approve', 'reject'] as const) {
  test(`a message whose work item moved is not decided by ${verdict}, in Desktop words`, async () => {
    const w = world()
    ;(w.workItems['wi_1'] as Mutable)['context'] = { input: { ...args, message: { ...args.message, body: 'Edited.' } } }
    const { reach, runs } = fakeJason(w)
    expect(await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), verdict, 'ada')).toEqual({ kind: 'held', note: STALE_SENTENCE })
    expect(deciding(runs)).toEqual([])
  })
}

test('a message whose work item cannot be read is not decided', async () => {
  const w = world()
  w.workItems = {}
  const { reach, runs } = fakeJason(w)
  const pressed = await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), 'approve', 'ada')
  expect(pressed.kind === 'held' && pressed.note).toMatch(/could not be checked against its work item.*work_item_not_found/)
  expect(deciding(runs)).toEqual([])
})

test('an approval that cannot be read again is not decided', async () => {
  const w = world()
  const drawn = drawnOf(w, 'apr_1')
  w.approvals = {}
  const { reach, runs } = fakeJason(w)
  const pressed = await pressApproval(reach, presses().change, drawn, 'approve', 'ada')
  expect(pressed.kind === 'held' && pressed.note).toMatch(/could not be read again.*approval_not_found/)
  expect(deciding(runs)).toEqual([])
})

for (const [code, message] of [
  ['approval_not_human', 'Only a person can approve this.'],
  ['decided_inside_a_run', 'This is a person\'s word and cannot be given from inside a run.'],
] as const) {
  test(`the refusal ${code} is shown as it is, and the item still waits`, async () => {
    const w = world()
    w.refuse = { code, message }
    const { reach, runs } = fakeJason(w)
    const p = presses()
    const pressed = await pressApproval(reach, p.change, drawnOf(w, 'apr_1'), 'approve', 'ada')
    expect(pressed).toEqual({ kind: 'held', note: `Refused: ${message} (${code}) It still waits.` })
    expect(runs.at(-1)).toEqual(['jason', 'approval', 'get', 'apr_1'])
    expect(p.now().busy).toEqual({})
  })
}

test('approval_not_pending is shown with who decided the item', async () => {
  const w = world()
  // Decided by somebody else between the read before the press and the command.
  w.before = () => Object.assign(w.approvals['apr_1'] as Mutable, { status: 'approved', decided_by: { type: 'human', id: 'bob' } })
  const { reach, runs } = fakeJason(w)
  const pressed = await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), 'reject', 'ada')
  expect(pressed).toEqual({ kind: 'decided', line: 'Approved by bob', note: "Refused: 'apr_1' is approved. (approval_not_pending)" })
  expect(deciding(runs)).toHaveLength(1)
  expect(runs.at(-1)).toEqual(['jason', 'approval', 'get', 'apr_1'])
})

test('a runtime that cannot be reached is said in the CLI words, and nothing is claimed', async () => {
  const w = world()
  w.refuse = { code: 'runtime_unreachable', message: 'The Jason runtime is not running.', exitCode: 3 }
  const { reach } = fakeJason(w)
  const pressed = await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), 'approve', 'ada')
  expect(pressed).toEqual({ kind: 'held', note: 'Refused: The Jason runtime is not running. (runtime_unreachable) It still waits.' })
})

test('a deciding command that does not finish is read again and decided by what the runtime holds', async () => {
  const w = world()
  w.crash = 'timed out'
  const { reach } = fakeJason(w)
  const pressed = await pressApproval(reach, presses().change, drawnOf(w, 'apr_1'), 'approve', 'ada')
  expect(pressed).toEqual({ kind: 'held', note: 'Refused: The command did not finish: timed out It still waits.' })
})

test('a recorded decision is never overwritten by a later outcome', () => {
  const decided = settledWith(noPresses, 'apr_1', { kind: 'decided', line: 'Approved by ada' })
  const later = settledWith(decided, 'apr_1', { kind: 'held', note: 'Refused: no. (approval_not_pending) It still waits.' })
  expect(later.settled['apr_1']).toEqual({ kind: 'decided', line: 'Approved by ada' })
})

// --- Questions ------------------------------------------------------------------------------------------------

test('an option answers the question with its label, as the person', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const pressed = await pressDecision(reach, presses().change, drawnOf(w, 'dec_1'), 0, 'ada')
  expect(pressed).toEqual({ kind: 'decided', line: 'Answered by ada: pause' })
  expect(runs).toEqual([
    ['jason', 'decision', 'get', 'dec_1'],
    ['jason', 'decision', 'answer', 'dec_1', '--answer=pause', '--option=pause', '--actor', 'human:ada'],
  ])
})

test('labels that look like options or files reach the command as they are', async () => {
  const labels = ['--actor=role:x', '-x', '"quoted"', '@file']
  const w = world()
  w.decisions['dec_1'] = aDecision('dec_1', labels)
  const { reach, runs } = fakeJason(w)
  for (const [index, label] of labels.entries()) {
    ;(w.decisions['dec_1'] as Mutable)['status'] = 'pending'
    const p = presses()
    await pressDecision(reach, p.change, drawnOf(w, 'dec_1'), index, 'ada')
    expect(deciding(runs).at(-1)).toEqual(['jason', 'decision', 'answer', 'dec_1', `--answer=${label}`, `--option=${label}`, '--actor', 'human:ada'])
  }
})

test('a question whose options moved decides nothing', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const drawn = drawnOf(w, 'dec_1')
  w.decisions['dec_1'] = aDecision('dec_1', ['continue', 'pause'])
  expect((await pressDecision(reach, presses().change, drawn, 0, 'ada')).kind).toBe('redraw')
  expect(deciding(runs)).toEqual([])
})

test('a question answered elsewhere is drawn as answered, and an option out of range decides nothing', async () => {
  const w = world()
  const { reach, runs } = fakeJason(w)
  const drawn = drawnOf(w, 'dec_1')
  expect((await pressDecision(reach, presses().change, drawn, 5, 'ada')).kind).toBe('held')
  Object.assign(w.decisions['dec_1'] as Mutable, { status: 'answered', chosen_option: 'continue', answer: 'continue', answered_by: { type: 'human', id: 'bob' } })
  expect(await pressDecision(reach, presses().change, drawn, 0, 'ada')).toEqual({ kind: 'decided', line: 'Answered by bob: continue' })
  expect(deciding(runs)).toEqual([])
})

test('a double press of two options runs one answer', async () => {
  const w = world()
  let release = () => {}
  w.hold = new Promise<void>(go => { release = go })
  const { reach, runs } = fakeJason(w)
  const p = presses()
  const drawn = drawnOf(w, 'dec_1')
  const first = pressDecision(reach, p.change, drawn, 0, 'ada')
  expect(await pressDecision(reach, p.change, drawn, 1, 'ada')).toEqual({ kind: 'busy' })
  release()
  expect(await first).toEqual({ kind: 'decided', line: 'Answered by ada: pause' })
  expect(deciding(runs)).toHaveLength(1)
})

// --- Small parts ----------------------------------------------------------------------------------------------

test('the decided line names who decided, from the runtime answer, never "you"', () => {
  const by = { type: 'human', id: 'ada' }
  expect(decidedLine({ id: 'apr_1', status: 'approved', decided_by: by })).toBe('Approved by ada')
  expect(decidedLine({ id: 'apr_1', status: 'rejected', decided_by: by })).toBe('Rejected by ada')
  expect(decidedLine({ id: 'dec_1', status: 'answered', answered_by: by, chosen_option: null, answer: 'in words' })).toBe('Answered by ada: in words')
  expect(decidedLine({ id: 'apr_1', status: 'superseded', decided_by: null })).toBe('No longer waiting: superseded.')
  for (const line of ['approved', 'rejected', 'answered'].map(status => decidedLine({ id: 'x', status, decided_by: by, answered_by: by }))) {
    expect(line).not.toMatch(/\byou\b/i)
  }
})

test('what the CLI prints is read as the item, the refusal, or its first line', () => {
  expect(saidBy(answer({ id: 'apr_1', status: 'pending' }))).toEqual({ ok: true, item: { id: 'apr_1', status: 'pending' } })
  expect(saidBy(refusal('approval_not_pending', 'It is approved.'))).toEqual({ ok: false, code: 'approval_not_pending', sentence: 'It is approved.' })
  expect(saidBy({ ...answer('', 2), stderr: "'--x' is not an option.\nRun 'jason --help' for usage." }))
    .toEqual({ ok: false, code: null, sentence: "'--x' is not an option." })
  expect(saidBy(answer('not json'))).toEqual({ ok: false, code: null, sentence: 'The command answered something that is not the item.' })
})

test('the work item check is Desktop check: the arguments whole, and the person', () => {
  const approval = anApproval() as Item
  expect(messageMoved(approval, aWorkItem() as Item)).toBe(false)
  const reordered = { id: 'wi_1', contact_id: 'cnt_1', context: { input: { message: { body: args.message.body, subject: args.message.subject, format: 'email' }, channel: 'email' } } }
  expect(messageMoved(approval, reordered as Item)).toBe(false)
  expect(messageMoved(approval, { ...aWorkItem(), contact_id: 'cnt_2' } as Item)).toBe(true)
  expect(messageMoved(anApproval('apr_1', 'campaign.activate') as Item, { id: 'wi_1', context: {} } as Item)).toBe(false)
  expect(approvalAsDrawn(approval, { ...approval, requested_at: 'later', decided_at: null })).toBe(true)
  expect(approvalAsDrawn(approval, { ...approval, status: 'approved' })).toBe(false)
})
