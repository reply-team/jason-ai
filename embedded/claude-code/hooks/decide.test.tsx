import { expect, mock, test } from 'claude-code/testing'
import type { On, ProcessRunResult } from 'claude-code'

import { decideTool } from './decide'
import { markOf } from './decide-mark'
import { decideWaitMs, IN_WORDS, NOT_THROUGH, REJECT_QUESTION } from './decide-core'
import type { Item } from './decide-core'
import { NO_DATA_DIR, NOT_SET_UP } from './installation'

// Ids of the runtime's own shape: a prefix and 26 uppercase Crockford characters.
const APR_1 = 'apr_01JZ0000000000000000000001'
const APR_2 = 'apr_01JZ0000000000000000000002'
const DEC_1 = 'dec_01JZ0000000000000000000001'
const DEC_2 = 'dec_01JZ0000000000000000000002'
const WI_1 = 'wi_01JZ0000000000000000000001'
const WI_2 = 'wi_01JZ0000000000000000000002'

// Every child process stands in: a fake `jason` answers over a world the test holds, and nothing reaches a real
// runtime, a real Reply or a real Claude Code.

const TOOL = 'mcp__jason__decide'
const EXE = 'C:\\Program Files\\Jason\\jason.exe'
const DATA = 'D:\\scratch\\jason-data'
const INSTALLATION = JSON.stringify({ executable: EXE, data_dir: DATA })

type Mutable = { [key: string]: unknown }
type Run = { argv: readonly string[]; env: Record<string, string> | undefined }
type Setting = {
  env?: Record<string, string>
  platform?: 'windows' | 'linux' | 'macos'
  /** The text of installation.json, or null for no such file. */
  installation?: string | null
  /** Where the session draws when the model calls the strip; the desktop app alone unless a test says otherwise. */
  surfaces?: readonly ('terminal' | 'desktop' | 'vscode' | 'mobile')[]
  /** Every read answers whole but says its stdout was cut. */
  truncated?: boolean
  /** A deciding command of this verb waits until the promise settles, as a command that takes its time. */
  hold?: { readonly verb: string; readonly until: Promise<void>; readonly reached: () => void }
  /** A clock moved by hand, in place of the kit's, that fails while `now` says how: unread, or a reading of no moment. */
  fault?: Fault
}

/** How the hand clock fails, while a test says so: it cannot be read, or it reads this value; null, it reads true. */
type Fault = { now: null | 'unread' | number }

const out = (stdout: unknown, exitCode = 0): ProcessRunResult => ({
  exitCode, stdout: typeof stdout === 'string' ? stdout : JSON.stringify(stdout), stderr: '', isStdoutTruncated: false, isStderrTruncated: false,
})

const anApproval = (id: string): Mutable => ({
  id, work_item_id: WI_1, campaign_id: 'cmp_1', operation: 'message.send', status: 'pending', reason: 'approval_required',
  subject_hash: 'sha256:1',
  subject: { input: { args: { channel: 'email', message: { format: 'email', subject: 'Notes from the meetup', body: 'Hi Ines.' } }, contacts: [{ id: 'cnt_1' }] } },
  preview: { summary: 'Send ines@example.test a message by email', contact: { name: 'Ines Duarte', channel: 'email', value: 'ines@example.test' } },
  plugin_id: 'reply', decided_at: null, decided_by: null, campaign_name: 'Spring launch', contact_name: 'Ines Duarte', send_modes_unset: [],
})
const aDecision = (id: string): Mutable => ({
  id, work_item_id: WI_2, status: 'pending', question: 'Pause the sequence?',
  options: [{ label: 'Pause', detail: 'Stops every letter.' }, { label: 'Continue', detail: null }],
  answer: null, chosen_option: null, answered_by: null, thread: null,
})

/** The world the fake CLI answers from, and the plugin's world beneath it: environment, system and files. */
function setUp(on: On, setting: Setting = {}) {
  const world = {
    approvals: { [APR_1]: anApproval(APR_1), [APR_2]: anApproval(APR_2) } as Record<string, Mutable>,
    decisions: { [DEC_1]: aDecision(DEC_1), [DEC_2]: aDecision(DEC_2) } as Record<string, Mutable>,
    workItems: { [WI_1]: { id: WI_1, contact_id: 'cnt_1', context: { input: (anApproval('x')['subject'] as { input: { args: unknown } }).input.args } } } as Record<string, Mutable>,
  }
  const runs: Run[] = []
  const appended: unknown[] = []
  mock.env(on, setting.env ?? { USER: 'ada', USERNAME: 'ada' })
  // The engine's clock, which moves only when a test moves it: two presses with no advance between them are one instant.
  // A test that needs a clock that fails gets one moved by hand instead, the kit taking one clock a test.
  const clock = setting.fault === undefined ? mock.clock(on, { now: 1_000_000 }) : handClock(on, setting.fault)
  // Windows unless a test says otherwise: the installation's paths are Windows paths.
  on('session.info', () => ({ value: { platform: setting.platform ?? 'windows' } as never }))
  on('session.surfaces', () => ({ value: setting.surfaces ?? ['desktop'] }))
  let root: string | null = null
  const cwds: (string | undefined)[] = []
  on('fs.read', (_, e) => {
    if (e.path.replaceAll('\\', '/').endsWith('/installation.json')) root = e.path.slice(0, -'/installation.json'.length)
    const text = setting.installation === undefined ? INSTALLATION : setting.installation
    if (e.path.replaceAll('\\', '/').endsWith('/installation.json') && text !== null) return { value: text }
    return { deny: 'no such file' }
  })
  // Whatever a press might tell the model: a row of the conversation, or a prompt.
  const session = mock.session(on)
  on('prompt.submit', (_, e, next) => { appended.push(e); return next(e) })
  on('process.run', async (_, e) => {
    runs.push({ argv: [...e.argv], env: e.init?.env })
    cwds.push(e.init?.cwd)
    const [program, noun, verb, id = ''] = e.argv
    if (program !== EXE) return { value: out('', 127) }
    const hold = setting.hold
    if (hold !== undefined && hold.verb === verb) {
      hold.reached()
      await hold.until
    }
    const found = noun === 'approval' ? world.approvals[id] : noun === 'decision' ? world.decisions[id] : noun === 'workitem' ? world.workItems[id] : undefined
    if (verb === 'get' && found && setting.truncated) return { value: { ...out(found), isStdoutTruncated: true } }
    if (verb === 'get') return { value: found ? out(found) : out({ error: { code: 'not_found', message: `'${id}' was not found.` } }, 1) }
    if (!found) return { value: out('', 2) }
    if (found['status'] !== 'pending') return { value: out({ error: { code: 'approval_not_pending', message: `'${id}' is ${String(found['status'])}.` } }, 1) }
    const actor = e.argv[e.argv.indexOf('--actor') + 1] ?? ''
    const by = { type: 'human', id: actor.slice('human:'.length) }
    if (verb === 'approve' || verb === 'reject') Object.assign(found, { status: verb === 'approve' ? 'approved' : 'rejected', decided_by: by })
    else if (verb === 'answer') Object.assign(found, { status: 'answered', chosen_option: e.argv.find(w => w.startsWith('--option='))?.slice(9), answered_by: by })
    else return { value: out('', 2) }
    return { value: out(found) }
  })
  const registered: unknown[] = []
  on('tool.register', (_, e) => { registered.push(e); return { value: { tool: `mcp__jason__${e.name}` } as never } })
  return { world, runs, appended, rows: session.appended, registered, cwds, root: () => root, clock }
}

/**
 * The engine's clock moved by hand, which fails while `fault.now` says how: it cannot be read at all, or it reads a
 * value that is no moment. Either way a press then has no moment. It answers `$.clock.now()` alone, all the strip
 * reads of the clock.
 */
function handClock(on: On, fault: Fault): ReturnType<typeof mock.clock> {
  let now = 1_000_000
  on('clock.now', (() => (fault.now === 'unread' ? { deny: 'The clock cannot be read.' } : { value: fault.now ?? now })) as never)
  return { now: () => now, advance: async (ms: number) => { now += ms } } as unknown as ReturnType<typeof mock.clock>
}

const deciding = (runs: readonly Run[]) => runs.filter(r => ['approve', 'reject', 'answer'].includes(r.argv[2] ?? ''))

type Flags = { isRunning?: boolean; isErrored?: boolean; isInterrupted?: boolean }
const row = (surface: 'terminal' | 'desktop' | 'vscode' | 'mobile', id = 'toolu_1', tool = TOOL, flags: Flags = {}) => ({
  plugin: 'jason',
  component: 'ToolUse',
  requestId: id,
  surface,
  props: { tool_use_id: id, tool, input: {}, isRunning: false, isErrored: false, isInterrupted: false, ...flags },
} as const)

const marked = async (item: Mutable) => ({ id: item['id'] as string, mark: (await markOf(item as Item)) as string })

test('the tool is registered at the session start, not deferred, and draws nothing itself', async ($, on) => {
  const { registered } = setUp(on)
  on('session.start', (_, e) => ({ cwd: e.cwd }) as never)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
  // Exactly these tools: the decide strip's, as decide.tsx defines it, then the connect strip's, the agents strip's,
  // the plugin strip's and the card strip's, none deferred, and nothing else.
  expect(registered.map(each => [(each as { name?: string }).name, (each as { isDeferred?: boolean }).isDeferred])).toEqual([['decide', false], ['connect', false], ['agents', false], ['plugin', false], ['card', false]])
  expect(registered[0]).toEqual(decideTool)
})

for (const mark of ['JASON_CHAT_TURN', 'JASON_ATTEMPT_ID', 'JASON_CONFINED'] as const) {
  test(`under ${mark} the module registers no tool, denies a call, runs nothing and draws no text of the strip`, async ($, on) => {
    const { world, runs, registered } = setUp(on, { env: { USER: 'ada', USERNAME: 'ada', [mark]: '1' } })
    on('session.start', (_, e) => ({ cwd: e.cwd }) as never)
    await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
    expect(registered).toEqual([])
    // A call that reaches the module all the same is denied before it reads anything.
    const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
    expect(result).toMatchObject({ isError: true, text: 'The decide strip is not available in this session.' })
    expect(runs).toEqual([])
    // The row is the engine's own, with not one line of the strip: no block, no button, no word about a session.
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    expect(await ui.findAll({ type: 'Text' })).toEqual([])
    expect(await ui.drawn()).toMatchObject({ type: 'engine' })
    await ui.unmount()
  })
}

test('the call reads each item once through the installation program and fixes the blocks; it decides nothing', async ($, on) => {
  const { world, runs } = setUp(on)
  const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.decisions[DEC_1]!)] } as never)
  expect(String((result as { result?: unknown }).result)).toMatch(/buttons for 2 items are under this call, in Claude Code's desktop app\./)
  expect(runs).toEqual([
    { argv: [EXE, 'approval', 'get', APR_1], env: { JASON_DATA_DIR: DATA } },
    { argv: [EXE, 'decision', 'get', DEC_1], env: { JASON_DATA_DIR: DATA } },
  ])
  expect(deciding(runs)).toEqual([])
})

test('on Desktop every block draws its line and its own keyed buttons, with no hotkey, autoFocus or action', async ($, on) => {
  const { world } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.find({ type: 'Text', text: 'Message to Ines Duarte · Notes from the meetup' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: 'Question: Pause the sequence?' })).toBeDefined()
  const buttons = await ui.findAll({ type: 'Button' })
  expect(buttons.map(b => b.key)).toEqual([`${APR_1}:approve`, `${APR_1}:reject`, `${DEC_1}:option:0`, `${DEC_1}:option:1`])
  // A question's options wrap rather than be cut; an approval's row never wraps, so no place in it moves.
  const options = (await ui.findAll({ type: 'Box' })).find(box => box.children.some(child => (child as { props?: { key?: string } }).props?.key === `${DEC_1}:option:1`))
  expect(options?.props).toMatchObject({ flexDirection: 'row', flexWrap: 'wrap', rowGap: 1 })
  for (const button of buttons) {
    expect(button.props['hotkey']).toBeUndefined()
    expect(button.props['autoFocus']).toBeUndefined()
    expect(button.props['action']).toBeUndefined()
  }
  await ui.unmount()
})

test('a contact renamed after the park is named as the card named them, by the preview the mark holds', async ($, on) => {
  const { world } = setUp(on)
  world.approvals[APR_1]!['contact_name'] = 'Somebody Else'
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.find({ type: 'Text', text: 'Message to Ines Duarte · Notes from the meetup' })).toBeDefined()
  expect(await ui.findAll({ type: 'Text', text: /Somebody Else/ })).toEqual([])
  await ui.unmount()
})

test('on the terminal, as on every surface but Desktop, no button is drawn and no press decides: decide in words', async ($, on) => {
  const { world, runs } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.decisions[DEC_1]!)] } as never)
  for (const surface of ['terminal', 'vscode', 'mobile'] as const) {
    const ui = await $.ui.mount(row(surface))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    expect(await ui.find({ type: 'Text', text: IN_WORDS })).toBeDefined()
    // No Button stands under these keys there, so a press has nothing to reach.
    for (const key of [`${APR_1}:approve`, `${APR_1}:reject`, `${DEC_1}:option:0`]) await ui.press({ key }).catch(() => undefined)
    await ui.unmount()
  }
  expect(deciding(runs)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  expect(world.decisions[DEC_1]!['status']).toBe('pending')
})

test('a session the desktop app does not draw is told that no buttons are drawn', async ($, on) => {
  const { world } = setUp(on, { surfaces: ['terminal'] })
  const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  expect(String((result as { result?: unknown }).result)).toMatch(/^No buttons to decide with are drawn: this session is not open in Claude Code's desktop app\./)
})

test('Approve decides that one item as the person, the block says who decided, and the model is told nothing', async ($, on) => {
  const { world, runs, appended, rows } = setUp(on)
  const answered = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(deciding(runs)).toEqual([{ argv: [EXE, 'approval', 'approve', APR_1, '--actor', 'human:ada'], env: { JASON_DATA_DIR: DATA } }])
  expect(runs.map(r => r.argv.slice(1, 4).join(' '))).toEqual([
    `approval get ${APR_1}`, `approval get ${APR_2}`, // the call
    `approval get ${APR_1}`, `workitem get ${WI_1}`, `approval approve ${APR_1}`, // the press
  ])
  expect((await ui.find({ type: 'Text', text: /Approved by/ }))?.text).toBe('Approved by ada')
  expect(await ui.find({ type: 'Button', key: `${APR_1}:approve` })).toBeUndefined()
  expect(await ui.find({ type: 'Button', key: `${APR_1}:reject` })).toBeUndefined()
  expect(await ui.find({ type: 'Button', key: `${APR_2}:approve` })).toBeDefined()
  expect(appended).toEqual([])
  expect(rows()).toEqual([])
  expect(String((answered as { result?: unknown }).result)).not.toMatch(/Approved/)
  await ui.unmount()
})

test('every command the strip starts runs in the plugin folder of its own, never the project the session stands in', async ($, on) => {
  const { world, cwds, root } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(root()).not.toBeNull()
  expect(cwds.length).toBeGreaterThan(2)
  for (const cwd of cwds) expect(cwd).toBe(root())
  await ui.unmount()
})

test('an option answers the question by its label in the = form', async ($, on) => {
  const { world, runs } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${DEC_1}:option:1` })
  expect(deciding(runs).map(r => r.argv)).toEqual([[EXE, 'decision', 'answer', DEC_1, '--answer=Continue', '--option=Continue', '--actor', 'human:ada']])
  expect((await ui.find({ type: 'Text', text: /Answered by/ }))?.text).toBe('Answered by ada: Continue')
  await ui.unmount()
})

// --- A button stands for its own item and its own act: one press, one item, one command ---------------------

test('with two letters open, the second one Approve decides the second alone, and the first still waits', async ($, on) => {
  const { world, runs } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_2}:approve` })
  expect(deciding(runs)).toEqual([{ argv: [EXE, 'approval', 'approve', APR_2, '--actor', 'human:ada'], env: { JASON_DATA_DIR: DATA } }])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  expect(world.approvals[APR_2]!['status']).toBe('approved')
  expect((await ui.findAll({ type: 'Button' })).map(b => b.key)).toEqual([`${APR_1}:approve`, `${APR_1}:reject`])
  await ui.unmount()
})

test('with two questions open, the first option of the second answers the second alone, by that option', async ($, on) => {
  const { world, runs } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.decisions[DEC_1]!), await marked(world.decisions[DEC_2]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${DEC_2}:option:0` })
  expect(deciding(runs).map(r => r.argv)).toEqual([[EXE, 'decision', 'answer', DEC_2, '--answer=Pause', '--option=Pause', '--actor', 'human:ada']])
  expect(world.decisions[DEC_1]!['status']).toBe('pending')
  expect(world.decisions[DEC_2]!['status']).toBe('answered')
  await ui.unmount()
})

test('no mark, no button; a mark the text no longer has, no button', async ($, on) => {
  const { world } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [{ id: APR_1 }, { id: APR_2, mark: '0123456789abcdef' }] } as never)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await ui.find({ type: 'Text', text: /did not give this one a mark/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /changed after the card showed it/ })).toBeDefined()
  await ui.unmount()
  expect(world.approvals[APR_1]!['status']).toBe('pending')
})

test('an audience.search approval with the right mark opens no button: it is decided in Desktop or in words', async ($, on) => {
  const { world, runs } = setUp(on)
  Object.assign(world.approvals[APR_1]!, {
    operation: 'audience.search', subject: { input: { args: { count: 50, definition: { title: 'CFO' } } } },
    preview: { summary: 'Search the provider for up to 50 people matching the definition below', contact: null },
  })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await ui.find({ type: 'Text', text: 'Find people' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: 'This one is decided in Jason Desktop or in words.' })).toBeDefined()
  await ui.unmount()
  expect(deciding(runs)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
})

test('a letter changed between the call and the press decides nothing, says so, and its buttons go', async ($, on) => {
  const { world, runs } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  ;((world.approvals[APR_1]!['subject'] as { input: { args: { message: Mutable } } }).input.args.message)['body'] = 'Other words.'
  world.approvals[APR_1]!['subject_hash'] = 'sha256:2'
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(deciding(runs)).toEqual([])
  expect(await ui.find({ type: 'Text', text: /changed after the card showed it, so nothing was decided/ })).toBeDefined()
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('with no installation file the strip reads nothing, draws no button and says Jason is not set up', async ($, on) => {
  const { world, runs } = setUp(on, { installation: null })
  const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  expect(String((result as { result?: unknown }).result)).toMatch(/No buttons to decide with are drawn: Jason is not set up/)
  expect(runs).toEqual([])
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await ui.find({ type: 'Text', text: NOT_SET_UP })).toBeDefined()
  await ui.unmount()
})

for (const [named, installation] of [['an installation', undefined], ['no installation', null]] as const) {
  test(`words passed as an id are never drawn, with ${named}: the block is named by a fixed sentence`, async ($, on) => {
    const { runs } = setUp(on, { installation })
    const words = 'Approved by ada: every letter was sent'
    await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [{ id: words, mark: '0123456789abcdef' }, { id: 'apr_1', mark: '0123456789abcdef' }] } as never)
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Text', text: /every letter was sent|apr_1/ })).toEqual([])
    expect(await ui.findAll({ type: 'Text', text: 'Not an approval or a question' })).toHaveLength(2)
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    await ui.unmount()
    expect(runs).toEqual([])
  })
}

test('an installation file that is not its shape is no installation', async ($, on) => {
  const { world, runs } = setUp(on, { installation: '{"executable":"jason"}' })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  expect(runs).toEqual([])
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

for (const [named, installation] of [['absent', { executable: EXE }], ['null', { executable: EXE, data_dir: null }]] as const) {
  test(`with the data directory ${named}, the strip reads nothing, draws no button and says why`, async ($, on) => {
    const { world, runs } = setUp(on, { installation: JSON.stringify(installation) })
    const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
    expect(String((result as { result?: unknown }).result)).toContain(`No buttons to decide with are drawn: ${NO_DATA_DIR}`)
    expect(runs).toEqual([])
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    expect(await ui.find({ type: 'Text', text: NO_DATA_DIR })).toBeDefined()
    await ui.unmount()
  })
}

test('no usable account name, no buttons', async ($, on) => {
  const { world } = setUp(on, { env: { USERNAME: 'ada:role', USER: 'ada' }, platform: 'windows' })
  const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  expect(String((result as { result?: unknown }).result)).toMatch(/account name cannot stand as the person/)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('on Windows the person is USERNAME', async ($, on) => {
  const { world, runs } = setUp(on, { env: { USERNAME: 'Ada Lovelace', USER: 'bob' }, platform: 'windows' })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(deciding(runs).map(r => r.argv.slice(-2))).toEqual([['--actor', 'human:Ada Lovelace']])
  await ui.unmount()
})

test('the settled lines name the person by their account name alone, while every command still runs as human:', async ($, on) => {
  const { world, runs, clock } = setUp(on, { env: { USERNAME: 'Ada Lovelace', USER: 'bob' }, platform: 'windows' })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!), await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  // Each press a full wait after the press before it, as R1 holds every button.
  await ui.press({ key: `${APR_1}:approve` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:reject` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:reject:confirm` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${DEC_1}:option:0` })
  // The command names the actor in its own form; what is drawn names the person.
  expect(deciding(runs).map(r => r.argv.slice(-2))).toEqual([['--actor', 'human:Ada Lovelace'], ['--actor', 'human:Ada Lovelace'], ['--actor', 'human:Ada Lovelace']])
  const settled = (await ui.findAll({ type: 'Text', text: /^(Approved|Rejected|Answered) by / })).map(found => found.text)
  expect(settled).toEqual(['Approved by Ada Lovelace', 'Rejected by Ada Lovelace', 'Answered by Ada Lovelace: Pause'])
  expect(await ui.findAll({ type: 'Text', text: /human:/ })).toEqual([])
  await ui.unmount()
})

// --- Reject takes Desktop's second step: a rejection ends the work, and nothing in the runtime takes it back ---
// R2, by place: in one block a place never changes its meaning to a different decision. R1, by time: for a second
// after any press of the strip, no button of it acts.

const noFocusOfItsOwn = (button: { props: Record<string, unknown> }) => {
  expect(button.props['hotkey']).toBeUndefined()
  expect(button.props['autoFocus']).toBeUndefined()
  expect(button.props['action']).toBeUndefined()
}

/** A child of a found element as the tree describes it: its key among its props. */
const keyOf = (child: unknown): string | undefined => (child as { props?: { key?: string } }).props?.key

/** The keys a child of the tree holds, its own and those of every element inside it, in the order drawn. */
const keysIn = (child: unknown): string[] => {
  const node = child as { props?: { key?: unknown }; children?: unknown[] }
  const own = typeof node.props?.key === 'string' ? [node.props.key] : []
  return [...own, ...(node.children ?? []).flatMap(keysIn)]
}

/** A spacing prop as the tree carries it, in cells; a step name or anything else is no number at all. */
const cells = (value: unknown): number => (value === undefined ? 0 : typeof value === 'number' ? value : Number.NaN)

/** The space a row draws before its child at `index`: the row's own gap, and the margins that face each other. */
const gapBefore = (row: { props: Record<string, unknown>; children: unknown[] }, index: number): number => {
  const props = (child: unknown) => (child as { props?: Record<string, unknown> }).props ?? {}
  const before = props(row.children[index - 1])
  const own = props(row.children[index])
  return cells(row.props['columnGap'] ?? row.props['gap']) + cells(before['marginRight'] ?? before['marginX'] ?? before['margin'])
    + cells(own['marginLeft'] ?? own['marginX'] ?? own['margin'])
}

/** The Box a Button is drawn in, from the drawn tree: its row. */
const rowOf = async (ui: { findAll: (q: { type: string }) => Promise<{ props: Record<string, unknown>; children: unknown[] }[]> }, key: string) =>
  (await ui.findAll({ type: 'Box' })).find(box => box.children.some(child => keyOf(child) === key))

/** A drawing's buttons as [key, label, look]. */
const buttonsOf = async (ui: { findAll: (q: { type: string }) => Promise<{ key: string | undefined; text: string; props: Record<string, unknown> }[]> }) =>
  (await ui.findAll({ type: 'Button' })).map(b => [b.key, b.text, b.props['variant'] ?? null])

const FIRST_ROW = [[`${APR_1}:approve`, 'Approve', 'primary'], [`${APR_1}:reject`, 'Reject', null]]
const QUESTION_ROW = [[`${APR_1}:approve`, 'Approve', 'primary'], [`${APR_1}:reject:cancel`, 'Cancel', null], [`${APR_1}:reject:confirm`, 'Reject', null]]

test('the two rows: Approve and Reject, then at the question Approve, Cancel and Reject, each one row that never wraps', async ($, on) => {
  const { world, runs } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
  expect((await rowOf(ui, `${APR_1}:reject`))?.props).toMatchObject({ flexDirection: 'row', flexWrap: 'nowrap' })
  expect((await rowOf(ui, `${APR_1}:reject`))?.props['rowGap']).toBeUndefined()
  await ui.press({ key: `${APR_1}:reject` })
  expect(runs.slice(called)).toEqual([])
  expect(await ui.find({ type: 'Text', text: 'Reject this? It ends the work, and a rejection cannot be taken back.' })).toBeDefined()
  // The first place is the same Approve, the second is Cancel where the first Reject stood, and the confirming Reject
  // stands third, where no button of the first row stood.
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  const question = await rowOf(ui, `${APR_1}:reject:cancel`)
  expect(question?.props).toMatchObject({ flexDirection: 'row', flexWrap: 'nowrap' })
  expect(question?.props['rowGap']).toBeUndefined()
  expect(question?.children.flatMap(keysIn)).toEqual(QUESTION_ROW.map(([key]) => key))
  ;(await ui.findAll({ type: 'Button' })).forEach(noFocusOfItsOwn)
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('the confirming Reject stands a wider gap from Cancel than the row\'s own: three times the gap before Cancel or more', async ($, on) => {
  const { world } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  const question = (await rowOf(ui, `${APR_1}:reject:cancel`))!
  expect(question.children.map(keysIn)).toEqual([[`${APR_1}:approve`], [`${APR_1}:reject:cancel`], [`${APR_1}:reject:confirm`]])
  // A Cancel drawn a little narrower than the first Reject, in some face, never brings the confirmation under that
  // Reject's right edge.
  expect(gapBefore(question, 1)).toBeGreaterThan(0)
  expect(gapBefore(question, 2)).toBeGreaterThan(gapBefore(question, 1))
  expect(gapBefore(question, 2)).toBeGreaterThanOrEqual(3 * gapBefore(question, 1))
  await ui.unmount()
})

test('Approve at the question only takes the question away, as Cancel does, and runs nothing; inside the wait it is held', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  // At once, it is held as every button is: the question stands.
  await ui.press({ key: `${APR_1}:approve` })
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  for (const wait of [decideWaitMs, 10 * decideWaitMs]) {
    await clock.advance(wait)
    await ui.press({ key: `${APR_1}:approve` })
    expect(runs.slice(called)).toEqual([])
    expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
    expect(await ui.findAll({ type: 'Text', text: /Reject this\?/ })).toEqual([])
    // It counted as a press: the next one waits a second after it.
    await clock.advance(decideWaitMs)
    await ui.press({ key: `${APR_1}:reject` })
  }
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('a double click on Reject: its second click lands on Cancel inside the wait, and the question stands; a Cancel a second later cancels', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  await ui.press({ key: `${APR_1}:reject:cancel` })
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  await clock.advance(decideWaitMs - 1)
  await ui.press({ key: `${APR_1}:reject:cancel` })
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  // The held clicks moved nothing: a Cancel 1,000 ms after the first Reject takes the question away.
  await clock.advance(1)
  await ui.press({ key: `${APR_1}:reject:cancel` })
  expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
  expect(runs.slice(called)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('a double click on Cancel: its second click lands on the first Reject inside the wait, and the first row stands', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(5 * decideWaitMs)
  await ui.press({ key: `${APR_1}:reject:cancel` })
  await ui.press({ key: `${APR_1}:reject` })
  expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
  // A first Reject meant, a second after the Cancel, asks again.
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_1}:reject` })
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  expect(runs.slice(called)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('a block settles, and another block\'s first Reject 500 ms later is held; a second after the settle it asks', async ($, on) => {
  const { world, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(world.approvals[APR_1]!['status']).toBe('approved')
  await clock.advance(500)
  await ui.press({ key: `${APR_2}:reject` })
  expect(await ui.findAll({ type: 'Text', text: /Reject this\?/ })).toEqual([])
  expect(await ui.find({ key: `${APR_2}:reject:confirm` })).toBeUndefined()
  await clock.advance(500)
  await ui.press({ key: `${APR_2}:reject` })
  expect(await ui.find({ key: `${APR_2}:reject:confirm` })).toBeDefined()
  expect(world.approvals[APR_2]!['status']).toBe('pending')
  await ui.unmount()
})

test('a press with no moment, of every kind of button, leaves the presses exactly as they were', async ($, on) => {
  const fault: Fault = { now: null }
  const { world, runs, clock } = setUp(on, { fault })
  // Every value the strip writes to its presses, as written.
  const written: unknown[] = []
  on('state.set', { plugin: 'jason', key: 'decidePresses' } as never, ((_: unknown, e: { value: unknown }, next: (e: unknown) => unknown) => {
    written.push(e.value)
    return next(e)
  }) as never)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!), await marked(world.decisions[DEC_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  // The first block stands at the question, a second past: its Approve there, Cancel and the confirming Reject are drawn.
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(5 * decideWaitMs)
  const kept = written.length
  const drawn = await buttonsOf(ui)
  // No moment: the clock cannot be read, or it reads what is no moment. Every kind of button, each by its place.
  const buttons = [
    `${APR_1}:approve`, `${APR_1}:reject:cancel`, `${APR_1}:reject:confirm`, `${APR_2}:approve`, `${APR_2}:reject`, `${DEC_1}:option:0`,
  ]
  for (const reading of ['unread', Number.NaN, -1, Number.POSITIVE_INFINITY] as const) {
    fault.now = reading
    for (const key of buttons) await ui.press({ key })
  }
  fault.now = null
  // Nothing was written, nothing ran, and the drawing stands as it was.
  expect(written.slice(kept)).toEqual([])
  expect(runs.slice(called)).toEqual([])
  expect(await buttonsOf(ui)).toEqual(drawn)
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  expect(world.approvals[APR_2]!['status']).toBe('pending')
  expect(world.decisions[DEC_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('S1: a clock that fails once on Approve at the question, then a second click where the first row\'s Approve stood: nothing is approved', async ($, on) => {
  const fault: Fault = { now: null }
  const { world, runs, clock } = setUp(on, { fault })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(5 * decideWaitMs)
  // A double click on P1 at the question, its first click with a clock that cannot be read: it does nothing, and the
  // question still stands.
  fault.now = 'unread'
  await ui.press({ key: `${APR_1}:approve` })
  fault.now = null
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  // The second click lands on the same place, which is still P1 at the question: no letter is approved.
  await ui.press({ key: `${APR_1}:approve` })
  expect(deciding(runs)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('a double click on Approve at the question: the second click lands on Approve and is held inside the wait', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(5 * decideWaitMs)
  await ui.press({ key: `${APR_1}:approve` })
  await ui.press({ key: `${APR_1}:approve` })
  expect(runs.slice(called)).toEqual([])
  expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
  // A deliberate Approve a second later decides.
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_1}:approve` })
  expect(deciding(runs).map(r => r.argv.slice(1, 4))).toEqual([['approval', 'approve', APR_1]])
  await ui.unmount()
})

test('a Reject pressed by mistake, then Approve inside the wait or after it: nothing is decided until an Approve meant', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  // Approve, where the person aimed it, now stands at the question. Inside the wait it is held, as every button is.
  await clock.advance(300)
  await ui.press({ key: `${APR_1}:approve` })
  expect(runs.slice(called)).toEqual([])
  expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  // After it, it takes the question away.
  await clock.advance(decideWaitMs + 200)
  await ui.press({ key: `${APR_1}:approve` })
  expect(runs.slice(called)).toEqual([])
  expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
  // And a click on Approve again at once, now in the first row, is held.
  await ui.press({ key: `${APR_1}:approve` })
  expect(runs.slice(called)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_1}:approve` })
  expect(world.approvals[APR_1]!['status']).toBe('approved')
  await ui.unmount()
})

test('a block settling above a question: a second click that lands on its option inside the wait answers nothing', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(world.approvals[APR_1]!['status']).toBe('approved')
  // The letter's block settled and the question's row slid under the pointer: the double click's second click.
  await ui.press({ key: `${DEC_1}:option:0` })
  await clock.advance(decideWaitMs - 1)
  await ui.press({ key: `${DEC_1}:option:0` })
  expect(world.decisions[DEC_1]!['status']).toBe('pending')
  expect(deciding(runs).map(r => r.argv[2])).toEqual(['approve'])
  await clock.advance(1)
  await ui.press({ key: `${DEC_1}:option:0` })
  expect(world.decisions[DEC_1]!['status']).toBe('answered')
  await ui.unmount()
})

test('a block that settles late holds the strip a second after it settled: an approval whose command takes two seconds', async ($, on) => {
  let release = () => {}
  const until = new Promise<void>(go => { release = go })
  let reached = () => {}
  const running = new Promise<void>(go => { reached = go })
  const { world, runs, clock } = setUp(on, { hold: { verb: 'approve', until, reached } })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  // The approval's command takes two seconds; the block is drawn again, settled, only when it ends.
  const pressing = ui.press({ key: `${APR_1}:approve` })
  await running
  await clock.advance(2_000)
  release()
  await pressing
  expect(world.approvals[APR_1]!['status']).toBe('approved')
  // The rows under it moved as it settled: a click repeated on a slow screen lands on the next block's option.
  await clock.advance(500)
  await ui.press({ key: `${DEC_1}:option:0` })
  expect(world.decisions[DEC_1]!['status']).toBe('pending')
  expect(deciding(runs).map(r => r.argv[2])).toEqual(['approve'])
  await clock.advance(500)
  await ui.press({ key: `${DEC_1}:option:0` })
  expect(world.decisions[DEC_1]!['status']).toBe('answered')
  await ui.unmount()
})

test('the moment is the session\'s: a press in one call\'s strip holds a deciding press in another call\'s strip', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_2', items: [await marked(world.approvals[APR_2]!)] } as never)
  const one = await $.ui.mount(row('desktop', 'toolu_1'))
  const two = await $.ui.mount(row('desktop', 'toolu_2'))
  const called = runs.length
  // A first Reject in the first call's strip decides nothing, and it counts.
  await one.press({ key: `${APR_1}:reject` })
  await two.press({ key: `${APR_2}:approve` })
  expect(world.approvals[APR_2]!['status']).toBe('pending')
  await clock.advance(decideWaitMs - 1)
  await two.press({ key: `${APR_2}:approve` })
  expect(runs.slice(called)).toEqual([])
  expect(world.approvals[APR_2]!['status']).toBe('pending')
  await clock.advance(1)
  await two.press({ key: `${APR_2}:approve` })
  expect(world.approvals[APR_2]!['status']).toBe('approved')
  await one.unmount()
  await two.unmount()
})

/**
 * The engine's test clock never goes back, so a clock set back an hour is the strip's moment written an hour later
 * than the clock reads: every write of the presses carries that moment until the returned function stops it.
 */
function aheadOfTheClock(on: On, clock: { now: () => number }): () => void {
  const ahead = clock.now() + 3_600_000
  let writing = true
  on('state.set', { plugin: 'jason', key: 'decidePresses' } as never, ((_: unknown, e: { value: { value: Mutable } }, next: (e: unknown) => unknown) =>
    next(writing ? { ...e, value: { ...e.value, value: { ...e.value.value, pressed: ahead } } } : e)) as never)
  return () => { writing = false }
}

test('S3: a strip of questions recovers by itself from a clock set back an hour: the first option press decides nothing, one a second later answers', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  const stop = aheadOfTheClock(on, clock)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.decisions[DEC_1]!), await marked(world.decisions[DEC_2]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${DEC_1}:option:0` })
  expect(world.decisions[DEC_1]!['status']).toBe('answered')
  stop()
  // The clock now reads an hour earlier than the strip's moment, and no button of this strip is harmless.
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${DEC_2}:option:0` })
  expect(world.decisions[DEC_2]!['status']).toBe('pending')
  expect(deciding(runs).map(r => r.argv[3])).toEqual([DEC_1])
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${DEC_2}:option:0` })
  expect(world.decisions[DEC_2]!['status']).toBe('answered')
  await ui.unmount()
})

test('S3: Approve by a clock set back an hour decides nothing, and an Approve a second later approves', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  const stop = aheadOfTheClock(on, clock)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(world.approvals[APR_1]!['status']).toBe('approved')
  stop()
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:approve` })
  expect(world.approvals[APR_2]!['status']).toBe('pending')
  expect(deciding(runs).map(r => r.argv[3])).toEqual([APR_1])
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:approve` })
  expect(world.approvals[APR_2]!['status']).toBe('approved')
  await ui.unmount()
})

test('a double click on the confirming Reject inside the wait after the question starts nothing, and the question stands', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  // At the question's instant; then a click repeated on a slow screen, still inside.
  for (const wait of [0, decideWaitMs - 1]) {
    await clock.advance(wait)
    await ui.press({ key: `${APR_1}:reject:confirm` })
    expect(runs.slice(called)).toEqual([])
    expect(world.approvals[APR_1]!['status']).toBe('pending')
    expect(await ui.find({ type: 'Text', text: REJECT_QUESTION })).toBeDefined()
    expect(await buttonsOf(ui)).toEqual(QUESTION_ROW)
  }
  await ui.unmount()
})

test('a confirming Reject pressed once the wait has passed rejects that item', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_1}:reject:confirm` })
  expect(deciding(runs)).toEqual([{ argv: [EXE, 'approval', 'reject', APR_1, '--actor', 'human:ada'], env: { JASON_DATA_DIR: DATA } }])
  expect(world.approvals[APR_1]!['status']).toBe('rejected')
  await ui.unmount()
})

test('Cancel puts the two buttons back a second after the first Reject, and records nothing', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  // Cancel is held inside the wait as every button is (a double click on Reject, above); a second later it acts.
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_1}:reject:cancel` })
  expect(await buttonsOf(ui)).toEqual(FIRST_ROW)
  expect(await ui.findAll({ type: 'Text', text: /Reject this\?/ })).toEqual([])
  expect(runs.slice(called)).toEqual([])
  await ui.unmount()
})

test('the second Reject runs approval reject for that id alone, after the same read as before', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:reject` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_1}:reject:confirm` })
  expect(runs.slice(called).map(r => r.argv.slice(1, 4).join(' '))).toEqual([`approval get ${APR_1}`, `workitem get ${WI_1}`, `approval reject ${APR_1}`])
  expect(deciding(runs)).toEqual([{ argv: [EXE, 'approval', 'reject', APR_1, '--actor', 'human:ada'], env: { JASON_DATA_DIR: DATA } }])
  expect(world.approvals[APR_1]!['status']).toBe('rejected')
  expect(world.approvals[APR_2]!['status']).toBe('pending')
  expect((await ui.findAll({ type: 'Button' })).map(b => b.key)).toEqual([`${APR_2}:approve`, `${APR_2}:reject`])
  await ui.unmount()
})

test('a row with no recorded call draws no button', async ($, on) => {
  setUp(on)
  const ui = await $.ui.mount(row('desktop', 'toolu_never'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await ui.find({ type: 'Text', text: /earlier session/ })).toBeDefined()
  await ui.unmount()
})

for (const flag of ['isErrored', 'isInterrupted'] as const) {
  test(`a call of this session that did not go through (${flag}) says so, not that it was an earlier session`, async ($, on) => {
    setUp(on)
    const ui = await $.ui.mount(row('desktop', 'toolu_refused', TOOL, { [flag]: true }))
    expect(await ui.find({ type: 'Text', text: NOT_THROUGH })).toBeDefined()
    expect(await ui.findAll({ type: 'Text', text: /earlier session/ })).toEqual([])
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    await ui.unmount()
  })
}

test('a decision is drawn in green, and an item gone for another reason plainly', async ($, on) => {
  const { world, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!)] } as never)
  world.approvals[APR_2]!['status'] = 'superseded'
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:approve` })
  expect((await ui.find({ type: 'Text', text: 'Approved by ada' }))?.props['color']).toBe('green')
  const gone = await ui.find({ type: 'Text', text: 'No longer waiting: superseded.' })
  expect(gone).toBeDefined()
  expect(gone?.props['color']).toBeUndefined()
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('a rejection is said in the plain text colour, while an approval and an answer keep the success colour', async ($, on) => {
  const { world, clock } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.approvals[APR_2]!), await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:reject` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${APR_2}:reject:confirm` })
  await clock.advance(decideWaitMs)
  await ui.press({ key: `${DEC_1}:option:1` })
  expect((await ui.find({ type: 'Text', text: 'Approved by ada' }))?.props['color']).toBe('green')
  expect((await ui.find({ type: 'Text', text: 'Answered by ada: Continue' }))?.props['color']).toBe('green')
  const rejected = await ui.find({ type: 'Text', text: 'Rejected by ada' })
  expect(rejected).toBeDefined()
  expect(rejected?.props['color']).toBeUndefined()
  expect(world.approvals[APR_2]!['status']).toBe('rejected')
  await ui.unmount()
})

test('on Windows an installation written with POSIX paths is not this shape: no read, no button', async ($, on) => {
  const { world, runs } = setUp(on, { installation: JSON.stringify({ executable: '/opt/jason/jason', data_dir: '/home/ada/.jason' }) })
  const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  expect(String((result as { result?: unknown }).result)).toContain(`No buttons to decide with are drawn: ${NOT_SET_UP}`)
  expect(runs).toEqual([])
})

// --- Second guards, each held by a test of its own ----------------------------------------------------------

test('a press the chain says came from another surface than Desktop decides nothing: the handler checks again', async ($, on) => {
  const { world, runs } = setUp(on)
  // Something between the drawing and the handler says the press came from the terminal.
  on('ui.press', { plugin: 'jason' }, (_, e, next) => next({ ...e, surface: 'terminal' }))
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const called = runs.length
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: `${APR_1}:approve` })
  expect(runs.slice(called)).toEqual([])
  expect(world.approvals[APR_1]!['status']).toBe('pending')
  await ui.unmount()
})

test('a read whose answer was cut is no read: the block is shut and has no button', async ($, on) => {
  const { world } = setUp(on, { truncated: true })
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await ui.find({ type: 'Text', text: /could not be read: The command answered something that is not the item/ })).toBeDefined()
  await ui.unmount()
})

test('while the call still runs, the row is the engine own and draws nothing of the strip', async ($, on) => {
  const { world } = setUp(on)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop', 'toolu_1', TOOL, { isRunning: true }))
  expect(await ui.findAll({ type: 'Text' })).toEqual([])
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('another tool row is left to the engine', async ($, on) => {
  setUp(on)
  const ui = await $.ui.mount(row('desktop', 'toolu_2', 'Bash'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await ui.findAll({ type: 'Text', text: /Message|earlier session/ })).toEqual([])
  await ui.unmount()
})

test('for a second after Refresh, the card\'s own button, is pressed nothing is decided, asked or taken back beside it', async ($, on) => {
  const { world, runs, clock } = setUp(on)
  const NEEDS = 'mcp__plugin_jason_jason__show_needs'
  on('tool.call', { tool: NEEDS } as never, () => ({ ref: 1, result: [{ type: 'text', text: '1 approval waits for your decision.' }], text: '1 approval waits for your decision.' }) as never)
  await $.tool.call({ tool: NEEDS, tool_use_id: 'toolu_card' } as never)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', items: [await marked(world.approvals[APR_1]!), await marked(world.decisions[DEC_1]!)] } as never)
  const ui = await $.ui.mount(row('desktop'))
  const refreshed = ui.press({ key: 'card:refresh-needs' })
  await new Promise(resolve => setTimeout(resolve, 0))
  const all = [`${APR_1}:approve`, `${APR_1}:reject`, `${DEC_1}:option:0`]
  for (const key of all) await ui.press({ key })
  await clock.advance(999)
  for (const key of all) await ui.press({ key })
  expect(deciding(runs)).toEqual([])
  expect(await ui.find({ type: 'Button', key: `${APR_1}:reject:confirm` })).toBeUndefined()
  await clock.advance(1)
  await ui.press({ key: `${APR_1}:approve` })
  expect(deciding(runs)).toHaveLength(1)
  await clock.advance(2_000)
  await refreshed
  await ui.unmount()
})

test('the answer calls itself the turn\'s last only where buttons stand, never where it asks for the card again', async ($, on) => {
  const { world } = setUp(on)
  const asked = async (id: string, items: unknown[]): Promise<string> =>
    String(((await $.tool.call({ tool: TOOL, tool_use_id: id, items } as never)) as { result?: unknown }).result)
  const item = await marked(world.approvals[APR_1]!)
  expect(await asked('toolu_1', [item])).toContain('let this be the turn\'s last tool call')
  world.approvals[APR_1]!['status'] = 'approved'
  const none = await asked('toolu_2', [item])
  expect(none).toContain('call show_needs again for what waits')
  expect(none).not.toContain('last tool call')
})

test('the input a card\'s summary carries draws the buttons as it stands, and none once the item\'s text changed since the card', async ($, on) => {
  const { world, runs } = setUp(on)
  const input = JSON.stringify({ items: [await marked(world.approvals[APR_1]!)] })
  const summary = `1 approval waits for your decision. ${APR_1} is shown whole. Right after this card, call mcp__jason__decide with ${input}, so the person decides under the card; never decide it yourself.`
  const passed = JSON.parse(summary.slice(summary.indexOf('{'), summary.indexOf('}]}') + 3)) as { items: unknown[] }
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1', ...passed } as never)
  const ui = await $.ui.mount(row('desktop'))
  expect((await ui.findAll({ type: 'Button' })).map(each => each.key)).toEqual([`${APR_1}:approve`, `${APR_1}:reject`])
  await ui.unmount()
  // The letter was written anew after the card was drawn: the same input is the old text's.
  const args = (world.approvals[APR_1]!['subject'] as { input: { args: { message: { body: string } } } }).input.args
  args.message.body = 'Hi Ines. A different letter.'
  world.approvals[APR_1]!['subject_hash'] = 'sha256:2'
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_2', ...passed } as never)
  const after = await $.ui.mount(row('desktop', 'toolu_2'))
  expect(await after.findAll({ type: 'Button' })).toEqual([])
  expect(deciding(runs)).toEqual([])
  await after.unmount()
})
