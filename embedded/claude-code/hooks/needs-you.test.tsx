import { expect, test } from 'claude-code/testing'

import { approvalGet, approvalList, decisionGet, decisionList, empty } from './needs-you-fixtures'

const TOOL = 'mcp__jason__needs_you'
const SURFACES = ['terminal', 'desktop', 'vscode', 'mobile'] as const

const row = (surface: (typeof SURFACES)[number], id: string, extra: Record<string, unknown> = {}) =>
  ({
    plugin: 'jason',
    component: 'ToolUse',
    requestId: id,
    surface,
    props: { tool_use_id: id, tool: TOOL, input: {}, isRunning: false, isErrored: false, isInterrupted: false, ...extra },
  }) as const

type Answer = { exitCode: number; stdout: string }
type Stand = (argv: readonly string[]) => Answer | 'missing'

const ok = (v: unknown): Answer => ({ exitCode: 0, stdout: JSON.stringify(v) })

// The CLI stands in by its argv: nothing real is ever run.
const fixtures: Stand = argv => {
  const [, noun, verb, id] = argv
  if (verb === 'list') return ok(noun === 'approval' ? approvalList : decisionList)
  const found = (noun === 'approval' ? approvalGet : decisionGet)[id ?? '']
  return found === undefined ? { exitCode: 1, stdout: '{"error":{"code":"not_found"}}' } : ok(found)
}

const setup = async ($: any, on: any, stand: Stand) => {
  const runs: string[][] = []
  on('env.get', () => ({ value: undefined }))
  on('process.run', (_: unknown, e: { argv: readonly string[] }) => {
    runs.push([...e.argv])
    const a = stand(e.argv)
    if (a === 'missing') return { deny: 'spawn jason ENOENT' }
    return { value: { exitCode: a.exitCode, stdout: a.stdout, stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
  })
  on('tool.register', () => ({ value: { tool: TOOL } }))
  on('session.start', (_: unknown, e: { cwd: string }) => ({ cwd: e.cwd }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  return runs
}

test('the card draws what waits on every surface, the row kept, and holds the letter whole', async ($, on) => {
  const runs = await setup($, on, fixtures)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1' })

  for (const surface of SURFACES) {
    const ui = await $.ui.mount(row(surface, 'toolu_1'))
    expect((await ui.find({ type: 'Text', text: /Needs you/ }))?.text).toBe('Needs you · 3')
    expect(await ui.find({ type: 'Text', text: /^Message$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^To Ines Duarte, ines@example.test$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^From owner@example.test$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Channel Email$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Follows: A reply to an earlier letter/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Subject \(not sent\): Notes from the meetup$/ })).toBeDefined()
    // The whole body, to its last line, in one plain Text.
    expect(await ui.find({ type: 'Text', text: /thanks for the talk[\s\S]*Three$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Why this message was flagged$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /A person asked you to look at this: It touches a price/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Their words: She asks about a price\.$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Start sequence$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Start the sequence Spring launch/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Pause outreach to Vireo Labs/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Pause until the news/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Keep going/ })).toBeDefined()
    // The only button is Check again, which decides nothing.
    expect(await ui.find({ type: 'Button', key: 'needs-you:again' })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /\u001b/ })).toBeUndefined()
    await ui.unmount()
  }

  expect(runs.length).toBe(2 + 3)
  for (const argv of runs) {
    expect(argv[0]).toBe('jason')
    expect(['list', 'get']).toContain(argv[2])
    expect(argv.some(a => /^(approve|reject|answer)$/.test(a))).toBe(false)
  }
})

test('the blocks are fixed at the call; Check again reads again and decides nothing', async ($, on) => {
  let waiting = true
  const runs = await setup($, on, argv => (waiting ? fixtures(argv) : argv[2] === 'list' ? ok(empty) : fixtures(argv)))
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_12' })
  const ui = await $.ui.mount(row('desktop', 'toolu_12'))
  waiting = false
  // The world moved on, the drawn card did not.
  expect((await ui.find({ type: 'Text', text: /Needs you/ }))?.text).toBe('Needs you · 3')
  await ui.press({ key: 'needs-you:again' })
  expect((await ui.find({ type: 'Text', text: /Needs you/ }))?.text).toBe('Needs you · 0')
  expect(runs.flat().some(a => /^(approve|reject|answer)$/.test(a))).toBe(false)
  await ui.unmount()
})

test('nothing waiting says so in Desktop\'s words', async ($, on) => {
  await setup($, on, () => ok(empty))
  const r = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_3' })
  expect(String((r as { result?: unknown }).result)).toBe('Nothing is waiting for your decision.')
  for (const surface of SURFACES) {
    const ui = await $.ui.mount(row(surface, 'toolu_3'))
    expect((await ui.find({ type: 'Text', text: /Needs you/ }))?.text).toBe('Needs you · 0')
    expect(await ui.find({ type: 'Text', text: /^Nothing is waiting for your decision\.$/ })).toBeDefined()
    await ui.unmount()
  }
})

test('more than one page says so', async ($, on) => {
  await setup($, on, argv => (argv[2] === 'list' && argv[1] === 'approval' ? ok({ ...approvalList, next_cursor: 'c1' }) : fixtures(argv)))
  const r = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_4' })
  expect(String((r as { result?: unknown }).result)).toMatch(/3\+ item\(s\)/)
  const ui = await $.ui.mount(row('desktop', 'toolu_4'))
  expect((await ui.find({ type: 'Text', text: /Needs you/ }))?.text).toBe('Needs you · 3+')
  await ui.unmount()
})

const plainLine = (name: string, id: string, stand: Stand, line: RegExp) =>
  test(name, async ($, on) => {
    await setup($, on, stand)
    const r = await $.tool.call({ tool: TOOL, tool_use_id: id })
    const text = String((r as { result?: unknown }).result)
    expect(text).toMatch(line)
    expect(text).not.toMatch(/Traceback|secret|html|ENOENT/)
    for (const surface of SURFACES) {
      const ui = await $.ui.mount(row(surface, id))
      expect(await ui.find({ type: 'Text', text: line })).toBeDefined()
      expect(await ui.find({ type: 'Text', text: /Needs you ·/ })).toBeUndefined()
      await ui.unmount()
    }
  })

plainLine('jason not found is one plain line', 'toolu_5', () => 'missing', /jason command was not found/)
plainLine('exit 3 is one plain line and no raw output', 'toolu_6', () => ({ exitCode: 3, stdout: 'Traceback at secret/path' }), /not running/)
plainLine('an unreadable answer is one plain line', 'toolu_7', () => ({ exitCode: 0, stdout: 'not json <html>' }), /cannot read/)

test('an id of the wrong shape never reaches argv', async ($, on) => {
  const bad = {
    items: [
      { ...approvalList.items[0], id: '--actor' },
      { ...approvalList.items[0], id: 'apr_1 --x' },
      { ...approvalList.items[0], id: 'dec_1' },
      { ...approvalList.items[0], id: '@apr_1' },
      approvalList.items[0],
    ],
    next_cursor: null,
  }
  const runs = await setup($, on, argv => (argv[1] === 'approval' && argv[2] === 'list' ? ok(bad) : fixtures(argv)))
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_8' })
  const gets = runs.filter(a => a[2] === 'get' && a[1] === 'approval')
  expect(gets).toEqual([['jason', 'approval', 'get', 'apr_1']])
})

test('tool.run answers the same facts as text and decides nothing', async ($, on) => {
  const runs = await setup($, on, fixtures)
  const r = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_9' })
  const text = String((r as { result?: unknown }).result)
  expect(text).toMatch(/3 item\(s\)/)
  expect(text).toMatch(/\[apr_1\] approval: Message to Ines Duarte, ines@example.test, subject "Notes from the meetup", campaign Spring launch/)
  expect(text).toMatch(/\[apr_2\] approval: Start sequence/)
  expect(text).toMatch(/\[dec_1\] question: Pause outreach.*options: Pause until the news \/ Keep going/)
  expect(text).toMatch(/The person decides in Jason itself/)
  expect(text).not.toMatch(/button/i)
  expect(text).not.toMatch(/thanks for the talk|show you what we built/)
  expect(runs.flat().some(a => /^(approve|reject|answer)$/.test(a))).toBe(false)
})

test('the card says it is reading while the tool runs', async ($, on) => {
  on('env.get', () => ({ value: undefined }))
  const ui = await $.ui.mount(row('desktop', 'toolu_10', { isRunning: true }))
  expect(await ui.find({ type: 'Text', text: /Reading what waits…/ })).toBeDefined()
  await ui.unmount()
})

test('another tool\'s row is left to the engine', async ($, on) => {
  on('ui.render', ($, e) => {
    const { Text } = $.ui.resolve(e)
    return <Text>engine</Text>
  })
  const ui = await $.ui.mount({ ...row('desktop', 'toolu_11'), props: { ...row('desktop', 'toolu_11').props, tool: 'Bash' } })
  expect(await ui.find({ type: 'Text', text: /Needs you/ })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /engine/ })).toBeDefined()
  await ui.unmount()
})

// The plugin is inert where the session is itself Jason's work: no tool, no drawing.
for (const name of ['JASON_ATTEMPT_ID', 'JASON_CONFINED', 'JASON_CHAT_TURN']) {
  test(`${name} set: no tool is registered and no card is drawn`, async ($, on) => {
    let registered = 0
    on('env.get', (_: unknown, e: { name: string }) => ({ value: e.name === name ? '1' : undefined }))
    on('tool.register', () => {
      registered += 1
      return { value: { tool: TOOL } }
    })
    on('session.start', (_: unknown, e: { cwd: string }) => ({ cwd: e.cwd }))
    on('ui.render', ($, e) => {
      const { Text } = $.ui.resolve(e)
      return <Text>engine</Text>
    })
    await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
    expect(registered).toBe(0)
    const ui = await $.ui.mount(row('desktop', 'toolu_13'))
    expect(await ui.find({ type: 'Text', text: /Needs you/ })).toBeUndefined()
    expect(await ui.find({ type: 'Text', text: /engine/ })).toBeDefined()
    await ui.unmount()
  })
}

test('with none of them set the tool is registered', async ($, on) => {
  let registered = 0
  on('env.get', () => ({ value: undefined }))
  on('tool.register', () => {
    registered += 1
    return { value: { tool: TOOL } }
  })
  on('session.start', (_: unknown, e: { cwd: string }) => ({ cwd: e.cwd }))
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  expect(registered).toBeGreaterThan(0)
})

test('a failed get is drawn as unread, never as a whole item', async ($, on) => {
  await setup($, on, argv => (argv[2] === 'get' ? { exitCode: 1, stdout: '{}' } : fixtures(argv)))
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_14' })
  const ui = await $.ui.mount(row('desktop', 'toolu_14'))
  expect(await ui.find({ type: 'Text', text: /^Its detail could not be read\.$/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /No options/ })).toBeUndefined()
  await ui.unmount()
})
