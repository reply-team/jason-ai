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

test('the card draws what waits on every surface, the row kept', async ($, on) => {
  const runs = await setup($, on, fixtures)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1' })

  for (const surface of SURFACES) {
    const ui = await $.ui.mount(row(surface, 'toolu_1'))
    expect((await ui.find({ type: 'Text', text: /Needs you/ }))?.text).toBe('Needs you · 3')
    expect(await ui.find({ type: 'Text', text: /^Message to Ines Duarte$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Subject: Notes from the meetup$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /thanks for the talk/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /^Start sequence$/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Start the sequence Spring launch/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Pause outreach to Vireo Labs/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Pause until the news/ })).toBeDefined()
    expect(await ui.find({ type: 'Text', text: /Keep going/ })).toBeDefined()
    // No button anywhere: this card only reads.
    expect(await ui.find({ type: 'Button' })).toBeUndefined()
    await ui.unmount()
  }

  // Reads only: one list and one get per item, nothing deciding.
  expect(runs.length).toBe(2 + 3)
  for (const argv of runs) {
    expect(argv[0]).toBe('jason')
    expect(['list', 'get']).toContain(argv[2])
    expect(argv.some(a => /^(approve|reject|answer)$/.test(a))).toBe(false)
  }
})

test('the letter keeps to its first lines and carries no escape', async ($, on) => {
  await setup($, on, fixtures)
  await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_2' })
  const ui = await $.ui.mount(row('terminal', 'toolu_2'))
  expect(await ui.find({ type: 'Text', text: /\u001b/ })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /^Three$/ })).toBeUndefined()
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
  expect(text).toMatch(/\[apr_1\] approval: Message to Ines Duarte, campaign Spring launch/)
  expect(text).toMatch(/\[apr_2\] approval: Start sequence/)
  expect(text).toMatch(/\[dec_1\] question: Pause outreach.*options: Pause until the news \/ Keep going/)
  expect(text).toMatch(/decides with the buttons on the card/)
  expect(text).not.toMatch(/thanks for the talk/)
  expect(runs.flat().some(a => /^(approve|reject|answer)$/.test(a))).toBe(false)
})

test('the card says it is reading while the tool runs', async ($) => {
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
