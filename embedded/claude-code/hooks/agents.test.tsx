import { expect, mock, test } from 'claude-code/testing'
import type { On } from 'claude-code'

import { agentsTool } from './agents'
import { actConsent, agentsWaitMs, NEW_AGENT_SENTENCE, REFRESH_SENTENCE } from './agents-core'

// The agents strip, under the Agents card. A press sends one fixed sentence as the person's own message and does
// nothing else: no program is started and no file is read or written by it, so every test also holds that nothing ran.

const TOOL = 'mcp__jason__agents'
const NEW = 'agents:new'
const REFRESH = 'agents:refresh'
const LINE = 'A press sends its words as your message: New agent starts setting one up, Refresh draws this list again.'
const NO_BUTTONS = 'No buttons are drawn here: ask the agent in words for a new agent, or for the Agents card again.'

type Surface = 'terminal' | 'desktop' | 'vscode' | 'mobile'
type Status = 'busy' | 'waiting' | 'idle'
type Setting = {
  env?: Record<string, string>
  surfaces?: readonly Surface[]
  /** What the session is doing, as `$.session.info()` says it; a test may change it between presses. None unless said. */
  state?: { status?: Status }
  /** What the engine answers a submit with: entered, or dropped with this reason. */
  drop?: string
  /** A submit waits until this settles. */
  hold?: Promise<void>
  /** The engine's clock read by hand, which a test may set back; the mocked clock, which never goes back, unless said. */
  hand?: { now: number }
}

type Submitted = { text: string; asUser: boolean }

function setUp(on: On, setting: Setting = {}) {
  const variables: Record<string, string> = setting.env ?? { USER: 'robin', PATH: '/usr/bin' }
  on('env.get', (_, e) => ({ value: variables[e.name] }) as never)
  const hand = setting.hand
  if (hand !== undefined) on('clock.now', (() => ({ value: hand.now })) as never)
  const clock = hand === undefined ? mock.clock(on, { now: 1_000_000 }) : null
  const state = setting.state ?? {}
  on('session.info', () => ({ value: { platform: 'linux', ...(state.status === undefined ? {} : { state: { status: state.status } }) } as never }))
  on('session.surfaces', () => ({ value: setting.surfaces ?? ['desktop'] }))
  const submitted: Submitted[] = []
  // The engine takes a press's `consent` before any hook hears the prompt, and the test kit shows no trace of it, so a
  // test sees the words and whether they came as the person's own; `actConsent` is pinned beside them.
  on('prompt.submit', async (_, e) => {
    const origin = e.origin as { kind?: string; asUser?: boolean }
    submitted.push({ text: e.text, asUser: origin.kind === 'plugin' && origin.asUser === true })
    if (setting.hold !== undefined) await setting.hold
    return (setting.drop === undefined ? { text: e.text } : { drop: setting.drop }) as never
  })
  const ran: unknown[] = []
  on('process.run', (_, e) => { ran.push(e.argv); return { deny: 'nothing is started by this strip' } })
  on('fs.read', (_, e) => { ran.push(e.path); return { deny: 'nothing is read by this strip' } })
  on('fs.write', (_, e) => { ran.push(e.path); return { deny: 'nothing is written by this strip' } })
  const registered: unknown[] = []
  on('tool.register', (_, e) => {
    registered.push(e)
    return { value: { tool: `mcp__jason__${e.name}` } as never }
  })
  on('session.start', (_, e) => ({ cwd: e.cwd }) as never)
  return { submitted, ran, registered, clock, state, variables }
}

type Flags = { isRunning?: boolean; isErrored?: boolean; isInterrupted?: boolean }
const row = (surface: Surface, id = 'toolu_1', tool = TOOL, flags: Flags = {}) => ({
  plugin: 'jason',
  component: 'ToolUse',
  requestId: id,
  surface,
  props: { tool_use_id: id, tool, input: {}, isRunning: false, isErrored: false, isInterrupted: false, ...flags },
} as const)

async function call($: { tool: { call: (input: never) => Promise<unknown> } }, id = 'toolu_1'): Promise<unknown> {
  return $.tool.call({ tool: TOOL, tool_use_id: id } as never)
}
const said = async ($: { tool: { call: (input: never) => Promise<unknown> } }, id = 'toolu_1'): Promise<string> =>
  String(((await call($, id)) as { result?: unknown }).result)

const texts = async (ui: { findAll: (q: { type: string }) => Promise<{ text: string }[]> }) => (await ui.findAll({ type: 'Text' })).map(each => each.text)
const keys = async (ui: { findAll: (q: { type: string }) => Promise<{ key?: string }[]> }) => (await ui.findAll({ type: 'Button' })).map(each => each.key)

test('the tool is registered at the session start, not deferred, and its description and schema are pinned', async ($, on) => {
  const { registered } = setUp(on)
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
  const tool = registered.find(each => (each as { name?: string }).name === 'agents')
  expect(tool).toEqual(agentsTool)
  expect(agentsTool.isDeferred).toBe(false)
  expect(agentsTool.inputSchema).toEqual({ type: 'object', properties: {}, additionalProperties: false })
  expect(agentsTool.description).toBe([
    'Call this right after show_agents drew the Agents card. It takes nothing and reads nothing. In Claude Code\'s desktop',
    'app the person\'s own buttons then stand right under the card: New agent and Refresh. A press sends one fixed',
    'sentence as the person\'s own message, which you answer as if they had typed it: New agent asks for a new agent to',
    'be set up with them, Refresh asks for the Agents card again. The strip creates, changes and runs nothing itself.',
  ].join(' '))
})

for (const mark of ['JASON_CHAT_TURN', 'JASON_ATTEMPT_ID', 'JASON_CONFINED'] as const) {
  test(`under ${mark} the strip registers no tool, denies a call and draws nothing`, async ($, on) => {
    const { registered, submitted } = setUp(on, { env: { USER: 'robin', [mark]: '1' } })
    await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
    expect(registered.filter(each => (each as { name?: string }).name === 'agents')).toEqual([])
    expect(await call($)).toMatchObject({ isError: true, text: 'The agents strip is not available in this session.' })
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    expect(await ui.findAll({ type: 'Text' })).toEqual([])
    expect(submitted).toEqual([])
    await ui.unmount()
  })
}

test('on the desktop app: one line and two buttons, New agent and Refresh, keyed, with no hotkey, autoFocus or action', async ($, on) => {
  const { ran } = setUp(on)
  const answer = await said($)
  expect(answer).toContain('New agent and Refresh are under this call in Claude Code\'s desktop app')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain(LINE)
  expect(await keys(ui)).toEqual([NEW, REFRESH])
  // The row wraps rather than be cut where the pane is narrow.
  const buttonRow = (await ui.findAll({ type: 'Box' })).find(box => box.children.some(child => (child as { props?: { key?: string } }).props?.key === REFRESH))
  expect(buttonRow?.props).toMatchObject({ flexDirection: 'row', flexWrap: 'wrap', rowGap: 1 })
  expect((await ui.find({ type: 'Button', key: NEW }))?.text).toBe('New agent')
  expect((await ui.find({ type: 'Button', key: REFRESH }))?.text).toBe('Refresh')
  for (const button of await ui.findAll({ type: 'Button' })) {
    const props = (button as { props?: Record<string, unknown> }).props ?? {}
    expect(props['hotkey']).toBeUndefined()
    expect(props['autoFocus']).toBeUndefined()
    expect(props['action']).toBeUndefined()
    expect(props['role']).toBeUndefined()
  }
  expect(ran).toEqual([])
  await ui.unmount()
})

for (const surface of ['terminal', 'vscode', 'mobile'] as const) {
  test(`on ${surface} one line says to ask in words, and no button is drawn`, async ($, on) => {
    setUp(on, { surfaces: [surface] })
    const answer = await said($)
    expect(answer).toContain('not open in Claude Code\'s desktop app')
    expect(answer).toContain('the person asks in words')
    const ui = await $.ui.mount(row(surface))
    expect(await texts(ui)).toEqual([NO_BUTTONS])
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    await ui.unmount()
  })
}

test('New agent sends its one fixed sentence as the person\'s own words, a press of theirs, and runs nothing', async ($, on) => {
  const { submitted, ran } = setUp(on)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: NEW })
  expect(submitted).toEqual([{ text: NEW_AGENT_SENTENCE, asUser: true }])
  expect(ran).toEqual([])
  expect(await keys(ui)).toEqual([NEW, REFRESH])
  await ui.unmount()
})

test('Refresh sends the sentence that draws the list again, as the person\'s own words', async ($, on) => {
  const { submitted, ran } = setUp(on)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: REFRESH })
  expect(submitted).toEqual([{ text: 'Show the Agents card again.', asUser: true }])
  expect(REFRESH_SENTENCE).toBe('Show the Agents card again.')
  expect(ran).toEqual([])
  await ui.unmount()
})

test('the two sentences are fixed words: no id, no name, nothing the model or the card passed', async () => {
  for (const sentence of [NEW_AGENT_SENTENCE, REFRESH_SENTENCE]) {
    expect(sentence).toMatch(/^[A-Za-z ,.:]+$/)
    expect(sentence).not.toMatch(/(cmp|prj|apr|dec|wi)_/)
  }
  // The words of the press itself, which make the turn it starts the person's, name the button and the strip alone: the
  // strip knows only that its own button was pressed, never that a card was drawn above it.
  expect(actConsent).toEqual({
    new: 'The person pressed the "New agent" button on Jason’s agents strip.',
    refresh: 'The person pressed the "Refresh" button on Jason’s agents strip.',
  })
})

test('a press the chain says came from another surface than the desktop app sends nothing', async ($, on) => {
  const { submitted } = setUp(on)
  on('ui.press', { plugin: 'jason' }, (_, e, next) => next({ ...e, surface: 'terminal' }))
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: NEW })
  expect(submitted).toEqual([])
  await ui.unmount()
})

test('a press reads inert again: a Desktop chat turn meanwhile sends nothing', async ($, on) => {
  const { submitted, variables } = setUp(on)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  variables['JASON_CHAT_TURN'] = '1'
  await ui.press({ key: NEW })
  expect(submitted).toEqual([])
  await ui.unmount()
})

test('for a second after any press no button of the strip acts, whichever row it stands in; a second later one does', async ($, on) => {
  const { submitted, clock } = setUp(on)
  if (clock === null) throw new Error('mocked clock')
  await call($, 'toolu_1')
  await call($, 'toolu_2')
  const first = await $.ui.mount(row('desktop', 'toolu_1'))
  const second = await $.ui.mount(row('desktop', 'toolu_2'))
  await first.press({ key: NEW })
  // A double click, the other button where the row may have moved, and another row's button: all inside the second.
  await first.press({ key: NEW })
  await first.press({ key: REFRESH })
  await clock.advance(agentsWaitMs - 1)
  await second.press({ key: REFRESH })
  expect(submitted.map(each => each.text)).toEqual([NEW_AGENT_SENTENCE])
  await clock.advance(1)
  await second.press({ key: REFRESH })
  expect(submitted.map(each => each.text)).toEqual([NEW_AGENT_SENTENCE, REFRESH_SENTENCE])
  await first.unmount()
  await second.unmount()
})

test('a press by a clock set back sends nothing, and its moment becomes the strip\'s: a press a second later acts', async ($, on) => {
  const hand = { now: 1_000_000 }
  const { submitted } = setUp(on, { hand })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: NEW })
  hand.now = 500_000
  await ui.press({ key: REFRESH })
  expect(submitted).toHaveLength(1)
  hand.now += agentsWaitMs - 1
  await ui.press({ key: REFRESH })
  expect(submitted).toHaveLength(1)
  hand.now += 1
  await ui.press({ key: REFRESH })
  expect(submitted.map(each => each.text)).toEqual([NEW_AGENT_SENTENCE, REFRESH_SENTENCE])
  await ui.unmount()
})

for (const status of ['busy', 'waiting'] as const) {
  test(`while the session is ${status} a press sends nothing, says why, and a press once it is idle sends`, async ($, on) => {
    const { submitted, clock, state } = setUp(on, { state: { status } })
    if (clock === null) throw new Error('mocked clock')
    await call($)
    const ui = await $.ui.mount(row('desktop'))
    await ui.press({ key: NEW })
    expect(submitted).toEqual([])
    expect(await texts(ui)).toContain('The agent is still working: press again once its turn has ended.')
    state.status = 'idle'
    await clock.advance(agentsWaitMs)
    await ui.press({ key: NEW })
    expect(submitted.map(each => each.text)).toEqual([NEW_AGENT_SENTENCE])
    expect(await texts(ui)).not.toContain('The agent is still working: press again once its turn has ended.')
    await ui.unmount()
  })
}

test('one press at a time: while a submit has not entered, a later press sends nothing', async ($, on) => {
  let release: () => void = () => {}
  const hold = new Promise<void>(resolve => { release = resolve })
  const { submitted, clock } = setUp(on, { hold })
  if (clock === null) throw new Error('mocked clock')
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  const pressed = ui.press({ key: NEW })
  await clock.advance(agentsWaitMs * 5)
  await ui.press({ key: REFRESH })
  release()
  await pressed
  expect(submitted.map(each => each.text)).toEqual([NEW_AGENT_SENTENCE])
  await ui.unmount()
})

test('a submit the engine dropped says that it was not sent', async ($, on) => {
  const { submitted } = setUp(on, { drop: 'A Stop stands.' })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: REFRESH })
  expect(submitted).toHaveLength(1)
  expect(await texts(ui)).toContain('It was not sent: ask the agent in words.')
  await ui.unmount()
})

test('a row with no recorded call draws no button and says so', async ($, on) => {
  setUp(on)
  const ui = await $.ui.mount(row('desktop', 'toolu_unknown'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await texts(ui)).toContain('These buttons belonged to a call this session does not hold: ask for the Agents card again.')
  await ui.unmount()
})

test('while the call still runs, and for another tool, the row is the engine\'s own', async ($, on) => {
  setUp(on)
  await call($)
  const running = await $.ui.mount(row('desktop', 'toolu_1', TOOL, { isRunning: true }))
  expect(await running.findAll({ type: 'Button' })).toEqual([])
  await running.unmount()
  const other = await $.ui.mount(row('desktop', 'toolu_1', 'mcp__jason__connect'))
  expect(await other.findAll({ type: 'Button' })).toEqual([])
  await other.unmount()
})
