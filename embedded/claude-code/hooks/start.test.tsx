import { expect, mock, test } from 'claude-code/testing'
import type { Engine } from 'claude-code/testing'
import type { On } from 'claude-code'

// The Start card. Every child process is a stand-in: `reply` answers by its arguments, the opener records its argv.

const TOOL = 'mcp__jason__start'
const LINK = 'https://connect.reply.io/l/7f3a9c2e1b'

type Answer = { exitCode: number; stdout?: string; stderr?: string }
type Replies = Record<string, Answer>

const json = (value: unknown): string => JSON.stringify(value)

const signedIn: Replies = {
  '--version': { exitCode: 0, stdout: '0.24.1\n' },
  'auth status --json': { exitCode: 0, stdout: json({ authenticated: true, profile: 'default', user: { username: 'robin@example.com' } }) },
  'account list --channel email --json': {
    exitCode: 0,
    stdout: json({ items: [
      { id: '11', channel: 'email', name: 'Robin Vale', address: 'robin@example.com', status: 'active', reply_status: 'connected' },
      { id: '12', channel: 'email', name: 'Sales', address: 'sales@example.com', status: 'inactive', reply_status: 'disconnected' },
    ] }),
  },
  'account list --channel linkedin --json': {
    exitCode: 0,
    stdout: json({ items: [{ id: '21', channel: 'linkedin', name: 'Robin on LinkedIn', address: 'linkedin.com/in/robin', status: 'active', reply_status: 'dailyLimitReached' }] }),
  },
  'account pending --channel email --json': {
    exitCode: 0,
    stdout: json({ items: [{ channel: 'email', id: 5, name: 'New Gmail', kind: 'connect', account_id: null, expires_at: '2026-12-01T10:00:00Z', expired: false }], supported: true, unsupported_channels: [] }),
  },
  'account pending --channel linkedin --json': { exitCode: 0, stdout: json({ items: [], supported: true, unsupported_channels: [] }) },
}

const signedOut: Replies = {
  '--version': { exitCode: 0, stdout: '0.24.1\n' },
  'auth status --json': { exitCode: 1, stdout: json({ authenticated: false, profile: 'default' }) },
}

const connected = (link: string): Answer => ({
  exitCode: 0,
  stdout: json({ channel: 'email', link, expires_at: '2026-12-01T10:00:00Z', pending_id: 9, kind: 'connect', link_kind: 'connection_link' }),
})

const WINDOWS_REPLY = 'C:\\npm\\reply.exe'

/**
 * A machine whose `reply` answers from `replies`, which the test may change between presses (none at all: no `reply`
 * can be started); everything else the module starts (the opener) is recorded and answers 0. On Windows `reply` is
 * an executable on the PATH.
 */
function world(on: On, replies: { current: Replies }, sysname = 'Linux') {
  const isWindows = sysname === 'Windows_NT'
  const reply = isWindows ? WINDOWS_REPLY : 'reply'
  const runs: { argv: string[]; timeoutMs: number | undefined }[] = []
  const prompts: string[] = []
  mock.env(on, isWindows ? { PATH: 'C:\\npm', PATHEXT: '.EXE', SystemRoot: 'C:\\Windows' } : { PATH: '/usr/local/bin:/usr/bin' })
  on('session.machine', () => ({ value: { sysname, release: '6.8.0', machine: 'x86_64', packageManagers: [], runtimes: [] } }))
  on('fs.stat', (_, e) => (e.path === reply ? { value: { kind: 'file', size: 1, mtimeMs: 0, isLink: false } } : { deny: 'ENOENT' }))
  on('process.run', (_, e) => {
    const argv = [...e.argv]
    runs.push({ argv, timeoutMs: e.init?.timeoutMs })
    if (argv[0] === reply && Object.keys(replies.current).length === 0) return { deny: 'spawn reply ENOENT' }
    const fallback: Answer = { exitCode: 1, stderr: json({ error: { code: 'not_stood_in' } }) }
    const answer = argv[0] === reply ? replies.current[argv.slice(1).join(' ')] ?? fallback : { exitCode: 0 }
    return { value: { exitCode: answer.exitCode, stdout: answer.stdout ?? '', stderr: answer.stderr ?? '', isStdoutTruncated: false, isStderrTruncated: false } }
  })
  on('prompt.submit', (_, e) => {
    prompts.push(e.text)
    return { text: e.text }
  })
  on('tool.register', () => ({ value: { tool: TOOL } }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  const replyArgs = () => runs.filter(run => run.argv[0] === reply).map(run => run.argv.slice(1).join(' '))
  return { runs, prompts, replyArgs }
}

const row = (surface: 'terminal' | 'desktop' | 'vscode' | 'mobile', tool = TOOL) => ({
  plugin: 'jason',
  component: 'ToolUse',
  requestId: 'toolu_1',
  surface,
  props: { tool_use_id: 'toolu_1', tool, input: {}, isRunning: false, isErrored: false, isInterrupted: false },
} as const)

/** The model's call: reads, keeps the facts for the card, and answers text. */
async function call($: Engine): Promise<string> {
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  const answered = await $.tool.call({ tool: TOOL })
  return String((answered as { result?: unknown }).result)
}

const texts = async (ui: { findAll: (q: { type: string }) => Promise<{ text: string }[]> }) =>
  (await ui.findAll({ type: 'Text' })).map(each => each.text)

test('not signed in: the sign-in button on every surface; its press signs in, reads again and tells the agent', async ($, on) => {
  const replies = { current: signedOut }
  const { runs, prompts, replyArgs } = world(on, replies)
  const said = await call($)
  expect(said).toContain('Reply: not signed in.')
  expect(said).toMatch(/buttons on the card under this call/)

  for (const surface of ['terminal', 'desktop', 'vscode', 'mobile'] as const) {
    const ui = await $.ui.mount(row(surface))
    expect(await texts(ui)).toContain('Not signed in')
    expect((await ui.find({ type: 'Button', key: 'start:sign-in' }))?.text).toBe('Sign in with Reply')
    expect(await ui.find({ type: 'Button', key: 'start:add-gmail' })).toBeUndefined()
    await ui.unmount()
  }

  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'auth login': { exitCode: 0 } }
  runs.length = 0
  await ui.press({ key: 'start:sign-in' })
  const login = runs.find(run => run.argv.join(' ') === 'reply auth login')
  expect(login?.timeoutMs).toBe(300_000)
  expect(replyArgs().slice(replyArgs().indexOf('auth login') + 1, replyArgs().indexOf('auth login') + 3)).toEqual(['--version', 'auth status --json'])
  expect(prompts).toEqual(['Signed in to Reply.'])
  expect(await texts(ui)).toContain('Signed in as robin@example.com')
  expect(await ui.find({ type: 'Button', key: 'start:sign-in' })).toBeUndefined()
  await ui.unmount()
})

test('a sign-in Reply refused: its words, and the agent is told nothing', async ($, on) => {
  const replies = { current: signedOut }
  const { prompts } = world(on, replies)
  await call($)
  const ui = await $.ui.mount(row('terminal'))
  replies.current = { ...signedOut, 'auth login': { exitCode: 1, stderr: 'The sign-in was cancelled.' } }
  await ui.press({ key: 'start:sign-in' })
  expect(prompts).toEqual([])
  expect(await texts(ui)).toContain('The sign-in was cancelled.')
  expect(await ui.find({ type: 'Button', key: 'start:sign-in' })).toBeDefined()
  await ui.unmount()
})

test('signed in: each channel\'s accounts in Desktop\'s state words, the links waiting, and the add buttons', async ($, on) => {
  world(on, { current: signedIn })
  const said = await call($)
  expect(said).toContain('Reply: signed in as robin@example.com (profile default).')
  expect(said).toContain('Email: Robin Vale <robin@example.com> (Connected); Sales <sales@example.com> (Disconnected).')
  expect(said).toContain('LinkedIn: Robin on LinkedIn <linkedin.com/in/robin> (Daily limit reached).')
  expect(said).toContain('Email links made and not used yet: New Gmail (waiting).')

  for (const surface of ['terminal', 'desktop'] as const) {
    const ui = await $.ui.mount(row(surface))
    const shown = await texts(ui)
    for (const words of ['Email', 'LinkedIn', 'Robin Vale', 'robin@example.com', 'Connected', 'Disconnected', 'Daily limit reached',
      'New Gmail', 'Link valid until 2026-12-01 10:00 UTC', 'Waiting', 'A link here is not shown again: add the account again to make a new link.']) {
      expect(shown).toContain(words)
    }
    for (const key of ['start:add-gmail', 'start:add-outlook', 'start:add-linkedin', 'start:check']) {
      expect(await ui.find({ type: 'Button', key })).toBeDefined()
    }
    expect(await ui.find({ type: 'Button', key: 'start:sign-in' })).toBeUndefined()
    await ui.unmount()
  }
})

test('a channel the Reply account lacks says so in Desktop\'s words, and offers no add button', async ($, on) => {
  const { replyArgs } = world(on, {
    current: { ...signedIn, 'account list --channel linkedin --json': { exitCode: 1, stderr: json({ error: { code: 'access.feature_unavailable', message: 'x' } }) } },
  })
  const said = await call($)
  expect(said).toContain('LinkedIn: this Reply account\'s plan or role does not include it.')
  expect(replyArgs()).not.toContain('account pending --channel linkedin --json')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('This Reply account has no LinkedIn.')
  expect(await ui.find({ type: 'Button', key: 'start:add-linkedin' })).toBeUndefined()
  expect(await ui.find({ type: 'Button', key: 'start:add-gmail' })).toBeDefined()
  await ui.unmount()
})

test('a Reply CLI below the minimum: the sentence, no act, no account read', async ($, on) => {
  const { replyArgs } = world(on, { current: { ...signedIn, '--version': { exitCode: 0, stdout: 'reply-cli 0.22.9' } } })
  const said = await call($)
  expect(said).toContain('older than 0.23.0')
  expect(said).toContain('npm install -g reply-cli')
  expect(replyArgs().filter(args => args.startsWith('account'))).toEqual([])
  const ui = await $.ui.mount(row('terminal'))
  expect(await texts(ui)).toContain('Managing Reply accounts here needs the Reply CLI 0.23.0 or later: update the Reply CLI.')
  expect((await ui.findAll({ type: 'Button' })).map(each => each.key)).toEqual(['start:check'])
  await ui.unmount()
})

test('no Reply CLI: the sentence and no act', async ($, on) => {
  world(on, { current: {} })
  const said = await call($)
  expect(said).toContain('The Reply CLI is not installed.')
  const ui = await $.ui.mount(row('terminal'))
  expect(await texts(ui)).toContain('The Reply CLI was not found.')
  expect((await ui.findAll({ type: 'Button' })).map(each => each.key)).toEqual(['start:check'])
  await ui.unmount()
})

for (const [sysname, opener] of [
  ['Linux', ['xdg-open', LINK]],
  ['Darwin', ['/usr/bin/open', LINK]],
] as const) {
  test(`Add Gmail on ${sysname}: the connect, then the link to the opener by argv, and the link nowhere else`, async ($, on) => {
    const replies = { current: signedIn }
    const { runs, prompts } = world(on, replies, sysname)
    const said = await call($)
    const ui = await $.ui.mount(row('desktop'))
    replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
    runs.length = 0
    await ui.press({ key: 'start:add-gmail' })
    expect(runs.map(run => run.argv)).toEqual([['reply', '--version'], ['reply', 'account', 'connect', '--channel', 'email', '--provider', 'gmail', '--json'], [...opener]])
    expect(await texts(ui)).toContain('Finish in your browser, then Check again.')
    expect(JSON.stringify(await ui.drawn())).not.toContain('connect.reply.io')
    expect(said).not.toContain('connect.reply.io')
    expect(prompts).toEqual([])
    await ui.unmount()
  })
}

test('Add Outlook on Windows: the connect names office365, and rundll32 from the system folder opens the link', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = world(on, replies, 'Windows_NT')
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider office365 --json': connected(LINK) }
  runs.length = 0
  await ui.press({ key: 'start:add-outlook' })
  expect(runs.map(run => run.argv)).toEqual([
    [WINDOWS_REPLY, '--version'],
    [WINDOWS_REPLY, 'account', 'connect', '--channel', 'email', '--provider', 'office365', '--json'],
    ['C:\\Windows\\System32\\rundll32.exe', 'url.dll,FileProtocolHandler', LINK],
  ])
  expect(await texts(ui)).toContain('Finish in your browser, then Check again.')
  await ui.unmount()
})

for (const bad of [
  'http://connect.reply.io/l/1',
  'https://connect.reply.io:8443/l/1',
  'https://robin@connect.reply.io/l/1',
  'https://robin:pw@connect.reply.io/l/1',
  'https://10.0.0.1/l/1',
  'https://0x7f.0x1/l/1',
  'https://[::1]/l/1',
  'https://localhost/l/1',
  'https://connect.reply.io/l/a b',
  'javascript:alert(1)',
]) {
  test(`a link Desktop would not open is opened nowhere: ${bad}`, async ($, on) => {
    const replies = { current: signedIn }
    const { runs } = world(on, replies)
    await call($)
    const ui = await $.ui.mount(row('terminal'))
    replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(bad) }
    runs.length = 0
    await ui.press({ key: 'start:add-gmail' })
    expect(runs.filter(run => run.argv[0] !== 'reply')).toEqual([])
    expect(await texts(ui)).toContain('The Reply CLI answered a link Jason does not open; the list is read again.')
    expect(JSON.stringify(await ui.drawn())).not.toContain(bad)
    await ui.unmount()
  })
}

test('a connect print of an older CLI, a shared page, is no link', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = world(on, replies)
  await call($)
  const ui = await $.ui.mount(row('terminal'))
  replies.current = {
    ...signedIn,
    'account connect --channel email --provider gmail --json': { exitCode: 0, stdout: json({ channel: 'email', link: LINK, kind: 'connect', link_kind: 'shared_page' }) },
  }
  runs.length = 0
  await ui.press({ key: 'start:add-gmail' })
  expect(runs.filter(run => run.argv[0] !== 'reply')).toEqual([])
  expect(await texts(ui)).toContain('Reply did not say how that ended; the list is read again to show where it stands.')
  await ui.unmount()
})

test('a connect Reply refused for the plan: Desktop\'s sentence, nothing opened', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = world(on, replies)
  await call($)
  const ui = await $.ui.mount(row('terminal'))
  replies.current = {
    ...signedIn,
    'account connect --channel email --provider gmail --json': { exitCode: 1, stderr: json({ error: { code: 'email_account.limit_reached' } }) },
  }
  runs.length = 0
  await ui.press({ key: 'start:add-gmail' })
  expect(runs.filter(run => run.argv[0] !== 'reply')).toEqual([])
  expect(await texts(ui)).toContain('This Reply account has reached the number of mailboxes its plan allows.')
  await ui.unmount()
})

test('Add LinkedIn asks one field, the name, then connects by it as one argument', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = world(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.find({ type: 'Input', key: 'start:linkedin-name' })).toBeUndefined()
  await ui.press({ key: 'start:add-linkedin' })
  expect(await ui.find({ type: 'Input', key: 'start:linkedin-name' })).toBeDefined()

  await ui.input({ key: 'start:linkedin-name', text: '   ' })
  expect(await texts(ui)).toContain('Name the LinkedIn account in one line of up to 100 characters.')
  expect(runs.filter(run => run.argv.includes('connect'))).toEqual([])

  replies.current = {
    ...signedIn,
    'account connect --channel linkedin --name=Robin --rest --json': { exitCode: 0, stdout: json({ channel: 'linkedin', link: LINK, kind: 'connect', link_kind: 'connection_link' }) },
  }
  runs.length = 0
  await ui.input({ key: 'start:linkedin-name', text: ' Robin --rest ' })
  expect(runs.map(run => run.argv)).toContainEqual(['reply', 'account', 'connect', '--channel', 'linkedin', '--name=Robin --rest', '--json'])
  expect(runs.map(run => run.argv)).toContainEqual(['xdg-open', LINK])
  expect(await ui.find({ type: 'Input', key: 'start:linkedin-name' })).toBeUndefined()
  expect(await texts(ui)).toContain('Finish in your browser, then Check again.')
  await ui.unmount()
})

test('Check again reads again and redraws', async ($, on) => {
  const replies = { current: signedOut }
  world(on, replies)
  await call($)
  const ui = await $.ui.mount(row('terminal'))
  expect(await texts(ui)).toContain('Not signed in')
  replies.current = signedIn
  await ui.press({ key: 'start:check' })
  expect(await texts(ui)).toContain('Signed in as robin@example.com')
  expect(await texts(ui)).toContain('Robin Vale')
  await ui.unmount()
})

test('the model\'s call runs no act, whatever it passes: it only reads, and tells the agent nothing more', async ($, on) => {
  const { runs, prompts } = world(on, { current: signedOut })
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  await $.tool.call({ tool: TOOL, campaign_id: 'cmp_01', goal: 'Meetings with fintech CFOs', audience: 'CFOs', style: 'short' })
  expect(runs.map(run => run.argv.join(' '))).toEqual(['reply --version', 'reply auth status --json'])
  expect(prompts).toEqual([])
})

test('another tool\'s row is left to the engine', async ($, on) => {
  on('ui.render', ($, e) => {
    const { Text } = $.ui.resolve(e)
    return <Text>engine</Text>
  })
  const ui = await $.ui.mount(row('desktop', 'Bash'))
  expect((await ui.find({ type: 'Text', text: /engine/ }))?.text).toBe('engine')
  expect(await ui.find({ type: 'Text', text: /Reply/ })).toBeUndefined()
  await ui.unmount()
})
