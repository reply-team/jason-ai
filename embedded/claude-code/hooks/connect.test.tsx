import { expect, mock, test } from 'claude-code/testing'
import type { On, ProcessRunResult } from 'claude-code'

import { revealWaitMs } from './agents-core'
import { connectTool } from './connect'
import { actWaitMs, NO_BUTTONS_HERE, NOT_READ } from './connect-core'
import { NO_DATA_DIR, NOT_SET_UP } from './installation'

// The connect strip. Every child process stands in: a fake `reply` answers by its arguments, the opener records its
// argv, and nothing reaches a real Reply, a real Jason or a real Claude Code.

const TOOL = 'mcp__jason__connect'
const EXE = 'C:\\Program Files\\Jason\\jason.exe'
const DATA = 'D:\\scratch\\jason-data'
const INSTALLATION = JSON.stringify({ executable: EXE, data_dir: DATA })
const POSIX_INSTALLATION = JSON.stringify({ executable: '/opt/jason/jason', data_dir: '/srv/jason' })
const POSIX_REPLY = '/usr/local/bin/reply'
const XDG_OPEN = '/usr/bin/xdg-open'
const LINK = 'https://connect.example.test/l/7f3a9c2e1b'
const NPM = 'C:\\Users\\robin\\AppData\\Roaming\\npm'
const NODE_DIR = 'C:\\Program Files\\nodejs'
const SCRIPT = `${NPM}\\node_modules\\reply-cli\\dist\\index.js`
const WINDOWS_REPLY = 'C:\\tools\\reply.exe'

// The batch file npm writes for an installed package's command.
const npmShim = [
  '@ECHO off', 'GOTO start', ':find_dp0', 'SET dp0=%~dp0', 'EXIT /b', ':start', 'SETLOCAL', 'CALL :find_dp0', '',
  'IF EXIST "%dp0%\\node.exe" (', '  SET "_prog=%dp0%\\node.exe"', ') ELSE (', '  SET "_prog=node"', '  SET PATHEXT=%PATHEXT:;.JS;=;%', ')', '',
  'endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\\node_modules\\reply-cli\\dist\\index.js" %*',
].join('\r\n')

type Answer = { exitCode: number; stdout?: string; stderr?: string }
type Replies = Record<string, Answer>
const json = (value: unknown): string => JSON.stringify(value)

/** What `jason route list` prints: the runtime's `route.list` answer (docs/api/fixtures/route.list/), its global default as given. */
const routes = (fallback: unknown): Answer => ({
  exitCode: 0,
  stdout: json({ routing_snapshot_id: 'rts_1', plugin_snapshot_id: 'snp_1', global: { default: fallback, operations: {}, channels: {} }, campaigns: [] }),
})

/** What `jason route resolve` prints: the runtime's answer (docs/api/fixtures/route.resolve/) for a campaign's sends on a channel. */
const through = (binding: unknown, plugin = 'reply'): Answer => ({
  exitCode: 0,
  stdout: json({ operation: 'message.send', campaign_id: 'cmp_5', plugin_id: plugin, plugin_status: 'valid', scope: 'campaign', binding, usable: true, problems: [] }),
})
const noRoute: Answer = { exitCode: 1, stdout: json({ error: { code: 'no_route', message: 'No route sends it.', retryable: false } }) }

/** A profile's sign-in and lists as the Reply CLI answers them, signed in as `username`. */
const signedInAs = (profile: string, username: string): Replies => ({
  '--version': { exitCode: 0, stdout: '0.25.0\n' },
  'auth status --json': { exitCode: 0, stdout: json({ authenticated: true, profile, user: { username } }) },
  'account list --channel email --json': { exitCode: 0, stdout: json({ items: [] }) },
  'account list --channel linkedin --json': { exitCode: 0, stdout: json({ items: [] }) },
  'account pending --channel email --json': { exitCode: 0, stdout: json({ items: [], supported: true, unsupported_channels: [] }) },
  'account pending --channel linkedin --json': { exitCode: 0, stdout: json({ items: [], supported: true, unsupported_channels: [] }) },
})

const signedIn: Replies = {
  '--version': { exitCode: 0, stdout: '0.25.0\n' },
  'auth status --json': { exitCode: 0, stdout: json({ authenticated: true, profile: 'default', user: { username: 'robin@example.test' } }) },
  'account list --channel email --json': { exitCode: 0, stdout: json({ items: [{ id: '11', channel: 'email', name: 'Robin Vale', address: 'robin@example.test', reply_status: 'connected' }] }) },
  'account list --channel linkedin --json': { exitCode: 0, stdout: json({ items: [] }) },
  'account pending --channel email --json': {
    exitCode: 0,
    stdout: json({ items: [{ channel: 'email', id: 5, name: 'New Gmail', kind: 'connect', account_id: null, expires_at: '2026-12-01T10:00:00Z', expired: false }], supported: true, unsupported_channels: [] }),
  },
  'account pending --channel linkedin --json': { exitCode: 0, stdout: json({ items: [], supported: true, unsupported_channels: [] }) },
}

const signedOutAs = (profile: string): Replies => ({
  '--version': { exitCode: 0, stdout: '0.25.0\n' },
  'auth status --json': { exitCode: 1, stdout: json({ authenticated: false, profile }) },
})

const signedOut: Replies = signedOutAs('default')

/**
 * The world where the strip and Jason's work part: Jason's global default names the profile `work`, signed in as robin,
 * while the Reply CLI is set to `default`, signed in as ada. A run that names no profile reads ada's.
 */
const parted = { account: 'work', current: 'default', profiles: { default: signedInAs('default', 'ada@example.test') } } as const

const connected = (link: string, channel = 'email'): Answer => ({
  exitCode: 0,
  stdout: json({ channel, link, expires_at: '2026-12-01T10:00:00Z', pending_id: 9, kind: 'connect', link_kind: 'connection_link' }),
})

type Surface = 'terminal' | 'desktop' | 'vscode' | 'mobile'
type Setting = {
  platform?: 'windows' | 'linux' | 'macos'
  env?: Record<string, string>
  /** The text of installation.json, or null for no such file. */
  installation?: string | null
  /** The files of the machine by path, beside installation.json. */
  files?: Record<string, string>
  surfaces?: readonly Surface[]
  /** A run of `reply` with these arguments waits until the promise settles. */
  hold?: { readonly args: string; readonly until: Promise<void>; readonly reached: () => void }
  /** The engine refuses to register the tool of this name. */
  refuse?: string
  /** More of the session's facts, over the platform. */
  info?: Record<string, unknown>
  /** What every program but reply exits with (the opener); 0 unless said. */
  openerExit?: number
  /** A run of `reply` with these arguments answers with its stdout said to be cut. */
  cut?: string
  /** The profile the Reply account Jason uses is: what `replies` answers for. `default` unless said. */
  account?: string
  /** The profile the Reply CLI is set to, which a run that names none acts as; the account's unless said. */
  current?: string
  /** The answers of the Reply CLI's other profiles, by profile. */
  profiles?: Record<string, Replies>
  /** What the installation's `jason route list` answers, or `deny` where it cannot be started; a global default to `reply` naming the account unless said. */
  routes?: Answer | 'deny'
  /** What its `jason route resolve` answers for a campaign's sends on each channel; no route on either unless said. */
  sends?: { email?: Answer; linkedin?: Answer }
  /** What `reply profile list --json` answers; the account and the current profile, the current one current, unless said. */
  profileList?: Answer
}

/**
 * A machine whose `reply` answers from `replies`, which a test may change between presses (empty: no `reply` can be
 * started). Linux unless a test says otherwise, where `reply` is started by its name; on Windows it is the executable
 * on the PATH. The Reply CLI answers each profile from its own table: a run that names one with `--profile` is that
 * profile's, a run that names none the current profile's, and `replies` is the table of the account's profile. The
 * installation's `jason` answers `route list`. Every other program (the opener) is recorded and answers 0.
 */
function setUp(on: On, replies: { current: Replies }, setting: Setting = {}) {
  const platform = setting.platform ?? 'linux'
  const isWindows = platform === 'windows'
  const files: Record<string, string> = setting.files ?? (isWindows ? { [WINDOWS_REPLY]: '' } : { [POSIX_REPLY]: '', [XDG_OPEN]: '' })
  const reply = isWindows
    ? Object.keys(files).find(file => /reply\.(exe|cmd)$/.test(file)) ?? WINDOWS_REPLY
    : Object.keys(files).find(file => file.endsWith('/reply')) ?? POSIX_REPLY
  const runs: { argv: string[]; timeoutMs: number | undefined; cwd: string | undefined; env: Record<string, string> | undefined }[] = []
  const account = setting.account ?? 'default'
  const current = setting.current ?? account
  const jason = isWindows ? EXE : '/opt/jason/jason'
  const prompts: string[] = []
  const registered: unknown[] = []
  const variables: Record<string, string> = setting.env ?? (isWindows
    ? { PATH: `C:\\tools;${NPM};${NODE_DIR}`, PATHEXT: '.COM;.EXE;.BAT;.CMD', SystemRoot: 'C:\\Windows', USERNAME: 'robin' }
    : { PATH: '/usr/local/bin:/usr/bin', USER: 'robin' })
  // Read at each get, so a test may change the environment between the call and a press.
  on('env.get', (_, e) => ({ value: variables[e.name] }) as never)
  // The engine's clock, which moves only when a test moves it: two presses with no advance between them are one instant.
  const clock = mock.clock(on, { now: 1_000_000 })
  on('session.info', () => ({ value: { platform, ...(setting.info ?? {}) } as never }))
  on('session.surfaces', () => ({ value: setting.surfaces ?? ['desktop'] }))
  let root: string | null = null
  // The test kit makes a path absolute on the host it runs on: on Windows a POSIX path gains a drive, and on another host
  // a Windows path gains the host's folder before its drive letter. Either way the machine's own path is read back.
  const pathOf = (path: string): string => (isWindows ? (path.search(/[A-Za-z]:\\/) >= 0 ? path.slice(path.search(/[A-Za-z]:\\/)) : path.slice(path.lastIndexOf('/') + 1)) : path.replace(/^[A-Za-z]:/, '').replaceAll('\\', '/'))
  const asked: string[] = []
  on('fs.read', (_, e) => {
    if (e.path.replaceAll('\\', '/').endsWith('/installation.json')) root = e.path.slice(0, -'/installation.json'.length)
    const installation = setting.installation === undefined ? (isWindows ? INSTALLATION : POSIX_INSTALLATION) : setting.installation
    if (e.path.replaceAll('\\', '/').endsWith('/installation.json')) return installation === null ? { deny: 'no such file' } : { value: installation }
    const at = pathOf(e.path)
    return Object.hasOwn(files, at) ? { value: files[at]! } : { deny: 'ENOENT' }
  })
  on('fs.stat', (_, e) => (asked.push(pathOf(e.path)), Object.hasOwn(files, pathOf(e.path)) ? { value: { kind: 'file', size: 1, mtimeMs: 0, isLink: false } as never } : { deny: 'ENOENT' }))
  on('process.run', async (_, e) => {
    const argv = [...e.argv]
    runs.push({ argv, timeoutMs: e.init?.timeoutMs, cwd: e.init?.cwd, env: e.init?.env as Record<string, string> | undefined })
    const fallback: Answer = { exitCode: 1, stderr: json({ error: { code: 'not_stood_in' } }) }
    if (argv[0] === jason) {
      const said = argv.slice(1).join(' ') === 'route list' ? setting.routes ?? routes({ plugin_id: 'reply', binding: { profile: account } }) : fallback
      const resolved = /^route resolve --campaign (\S+) --operation message\.send --channel (email|linkedin)$/.exec(argv.slice(1).join(' '))
      if (resolved !== null) {
        const answer = setting.sends?.[resolved[2] as 'email' | 'linkedin'] ?? noRoute
        return { value: { exitCode: answer.exitCode, stdout: answer.stdout ?? '', stderr: answer.stderr ?? '', isStdoutTruncated: false, isStderrTruncated: false } }
      }
      if (said === 'deny') return { deny: 'spawn jason ENOENT' }
      return { value: { exitCode: said.exitCode, stdout: said.stdout ?? '', stderr: said.stderr ?? '', isStdoutTruncated: false, isStderrTruncated: false } }
    }
    const isReply = argv[0] === reply || (argv[1] === SCRIPT)
    const args = argv.slice(argv[1] === SCRIPT ? 2 : 1).join(' ')
    if (isReply && setting.hold?.args === args) {
      setting.hold.reached()
      await setting.hold.until
    }
    if (isReply && Object.keys(replies.current).length === 0) return { deny: 'spawn reply ENOENT' }
    const named = /^--profile (\S+) (.+)$/.exec(args)
    const [profile, verb] = named === null ? [current, args] : [named[1]!, named[2]!]
    const table = profile === account ? replies.current : setting.profiles?.[profile] ?? {}
    const listed = setting.profileList ?? { exitCode: 0, stdout: json({ current, available: [...new Set(['default', account, current])] }) }
    const answer = !isReply ? { exitCode: setting.openerExit ?? 0 }
      : args === '--version' ? replies.current[args] ?? fallback
        : args === 'profile list --json' ? listed
          : table[verb] ?? fallback
    const result: ProcessRunResult = { exitCode: answer.exitCode, stdout: answer.stdout ?? '', stderr: answer.stderr ?? '', isStdoutTruncated: isReply && setting.cut === args, isStderrTruncated: false }
    return { value: result }
  })
  on('prompt.submit', (_, e) => { prompts.push(e.text); return { text: e.text } as never })
  on('tool.register', (_, e) => {
    if (e.name === setting.refuse) return { deny: 'refused' }
    registered.push(e)
    return { value: { tool: `mcp__jason__${e.name}` } as never }
  })
  on('session.start', (_, e) => ({ cwd: e.cwd }) as never)
  const replyArgs = () => runs.filter(run => run.argv[0] === reply || run.argv[1] === SCRIPT).map(run => run.argv.slice(run.argv[1] === SCRIPT ? 2 : 1).join(' '))
  const jasonRuns = () => runs.filter(run => run.argv[0] === jason)
  const others = () => runs.filter(run => run.argv[0] !== reply && run.argv[1] !== SCRIPT && run.argv[0] !== jason).map(run => run.argv)
  return { runs, prompts, registered, replyArgs, jasonRuns, others, asked, root: () => root, clock }
}

type Flags = { isRunning?: boolean; isErrored?: boolean; isInterrupted?: boolean }
const row = (surface: Surface, id = 'toolu_1', tool = TOOL, flags: Flags = {}) => ({
  plugin: 'jason',
  component: 'ToolUse',
  requestId: id,
  surface,
  props: { tool_use_id: id, tool, input: {}, isRunning: false, isErrored: false, isInterrupted: false, ...flags },
} as const)

/** The model's call, which only reads: the sentence it answers. */
async function call($: { tool: { call: (input: never) => Promise<unknown> } }, id = 'toolu_1'): Promise<string> {
  const answered = await $.tool.call({ tool: TOOL, tool_use_id: id } as never)
  return String((answered as { result?: unknown }).result)
}

const texts = async (ui: { findAll: (q: { type: string }) => Promise<{ text: string }[]> }) => (await ui.findAll({ type: 'Text' })).map(each => each.text)
const keys = async (ui: { findAll: (q: { type: string }) => Promise<{ key?: string }[]> }) => (await ui.findAll({ type: 'Button' })).map(each => each.key)

test('the tool is registered at the session start, not deferred', async ($, on) => {
  const { registered } = setUp(on, { current: signedOut })
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
  expect(registered).toContainEqual(expect.objectContaining({ name: 'connect', isDeferred: false }))
})

test('a strip whose tool cannot be registered leaves the other standing', async ($, on) => {
  // The engine refuses the decide strip's registration: the connect strip's is still made.
  const { registered } = setUp(on, { current: signedOut }, { refuse: 'decide' })
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
  expect(registered.map(each => (each as { name?: string }).name)).toContain('connect')
  expect(registered.map(each => (each as { name?: string }).name)).not.toContain('decide')
})

for (const mark of ['JASON_CHAT_TURN', 'JASON_ATTEMPT_ID', 'JASON_CONFINED'] as const) {
  test(`under ${mark} the strip registers no tool, denies a call, runs nothing and draws nothing`, async ($, on) => {
    const { runs, registered } = setUp(on, { current: signedOut }, { env: { USER: 'robin', PATH: '/usr/bin', [mark]: '1' } })
    await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
    expect(registered.filter(each => (each as { name?: string }).name === 'connect')).toEqual([])
    const result = await $.tool.call({ tool: TOOL, tool_use_id: 'toolu_1' } as never)
    expect(result).toMatchObject({ isError: true, text: 'The connect strip is not available in this session.' })
    expect(runs).toEqual([])
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    expect(await ui.findAll({ type: 'Text' })).toEqual([])
    await ui.unmount()
  })
}

test('not signed in, on the desktop app: the one line, Sign in with Reply and Check again, keyed, with no hotkey, autoFocus or action', async ($, on) => {
  setUp(on, { current: signedOut })
  const said = await call($)
  expect(said).toContain('Reply account “default”: not signed in.')
  expect(said).toContain('under this call in Claude Code\'s desktop app')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('Reply account “default”: not signed in.')
  expect(await keys(ui)).toEqual(['connect:sign-in', 'connect:check'])
  for (const button of await ui.findAll({ type: 'Button' })) {
    const props = (button as { props?: Record<string, unknown> }).props ?? {}
    expect(props['hotkey']).toBeUndefined()
    expect(props['autoFocus']).toBeUndefined()
    expect(props['action']).toBeUndefined()
  }
  expect((await ui.find({ type: 'Button', key: 'connect:sign-in' }))?.text).toBe('Sign in with Reply')
  await ui.unmount()
})

for (const [named, answer] of [
  ['a store error, printed on stderr alone', { exitCode: 1, stderr: json({ error: { code: 'store.read', title: 'The credentials could not be read.' } }) }],
  ['an answer that is no object', { exitCode: 0, stdout: 'Signed in.\n' }],
  ['an exit no sign-in ends with', { exitCode: 4, stdout: json({ authenticated: false, profile: 'default' }) }],
] as const) {
  test(`a sign-in that could not be read (${named}) is said as that, with Check again and no Sign in, which would replace one the strip cannot see`, async ($, on) => {
    setUp(on, { current: { ...signedIn, 'auth status --json': answer } })
    const said = await call($)
    expect(said).toContain('Reply account “default”: the sign-in could not be read.')
    expect(said).not.toContain('signing it in')
    const ui = await $.ui.mount(row('desktop'))
    expect(await texts(ui)).toContain('Reply account “default”: the sign-in could not be read.')
    expect(await keys(ui)).toEqual(['connect:check'])
    await ui.unmount()
  })
}

test('a Reply account the Reply CLI does not hold is not signed in, offers no Sign in, and is sent to Jason Desktop\'s Accounts page', async ($, on) => {
  // reply-cli refuses a run that names a profile it does not hold (src/profile.ts, resolve_profile): exit 2, and on
  // --json this one line on stderr.
  const unknown = { exitCode: 2, stderr: json({ error: { code: 'usage.profile', title: 'Unknown profile \'work\'.', hint: 'Create it with `profile add work`, or omit --profile for the default.' } }) }
  const { replyArgs } = setUp(on, { current: { ...signedInAs('work', 'robin@example.test'), 'auth status --json': unknown } }, parted)
  const said = await call($)
  expect(said).toContain('Reply account “work”: not signed in. The person signs it in on Jason Desktop’s Accounts page, which also adds it to the Reply CLI.')
  expect(replyArgs().filter(args => args.includes('account '))).toEqual([])
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('Reply account “work”: not signed in. Sign it in on Jason Desktop’s Accounts page, which also adds it to the Reply CLI.')
  expect(await keys(ui)).toEqual(['connect:check'])
  await ui.unmount()
})

for (const surface of ['terminal', 'vscode', 'mobile'] as const) {
  test(`on ${surface} the line is drawn and no button: the person goes to Jason Desktop`, async ($, on) => {
    setUp(on, { current: signedOut }, { surfaces: [surface] })
    const said = await call($)
    expect(said).toContain('not open in Claude Code\'s desktop app')
    expect(said).toContain('the person signs in and connects mailboxes and LinkedIn accounts on Jason Desktop’s Accounts page.')
    const ui = await $.ui.mount(row(surface))
    expect(await texts(ui)).toContain('Reply account “default”: not signed in.')
    expect(await texts(ui)).toContain('No account buttons are drawn here: sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop’s Accounts page.')
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    await ui.unmount()
  })
}

test('Sign in with Reply signs in the Reply account Jason uses, never the CLI\'s current profile: reply auth login with its profile and Desktop\'s limit, read again, one sentence told', async ($, on) => {
  const replies = { current: signedOutAs('work') }
  const { runs, prompts, replyArgs } = setUp(on, replies, parted)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedInAs('work', 'robin@example.test'), 'auth login': { exitCode: 0 } }
  runs.length = 0
  await ui.press({ key: 'connect:sign-in' })
  expect(runs.find(run => run.argv.join(' ') === `${POSIX_REPLY} --profile work auth login`)?.timeoutMs).toBe(300_000)
  const after = replyArgs().slice(replyArgs().indexOf('--profile work auth login') + 1)
  expect(after.slice(0, 2)).toEqual(['--version', '--profile work auth status --json'])
  expect(prompts).toEqual(['Signed in to Reply account “work”.'])
  expect(await texts(ui)).toContain('Reply account “work”: signed in as robin@example.test.')
  expect(await ui.find({ type: 'Button', key: 'connect:sign-in' })).toBeUndefined()
  expect(await keys(ui)).toEqual(['connect:add-gmail', 'connect:add-outlook', 'connect:add-linkedin', 'connect:check'])
  // Four buttons wrap rather than be cut where the pane is narrow.
  const buttonRow = (await ui.findAll({ type: 'Box' })).find(box => box.children.some(child => (child as { props?: { key?: string } }).props?.key === 'connect:check'))
  expect(buttonRow?.props).toMatchObject({ flexDirection: 'row', flexWrap: 'wrap', rowGap: 1 })
  await ui.unmount()
})

for (const [named, after, drawn] of [
  ['the default moved to another Reply account', routes({ plugin_id: 'reply', binding: { profile: 'other' } }), 'Reply account “other”: signed in as ada@example.test.'],
  ['which Reply account is the default could not be read', { exitCode: 3, stderr: 'Jason is not running. Start it with jason runtime start.' }, 'Which Reply account is the default could not be read.'],
] as const) {
  test(`a sign-in whose read after it is not of the row's Reply account (${named}) is never said to have failed: no line, nothing told, that read drawn`, async ($, on) => {
    const replies = { current: signedOutAs('work') }
    const setting: Setting = { ...parted, profiles: { ...parted.profiles, other: signedInAs('other', 'ada@example.test') } }
    const { runs, prompts } = setUp(on, replies, setting)
    await call($)
    const ui = await $.ui.mount(row('desktop'))
    replies.current = { ...signedInAs('work', 'robin@example.test'), 'auth login': { exitCode: 0 } }
    setting.routes = after
    runs.length = 0
    await ui.press({ key: 'connect:sign-in' })
    // The sign-in is the row's account's; only the read after it learns the default again.
    expect(runs.map(run => run.argv.slice(1).join(' ')).slice(0, 4)).toEqual(['--version', '--profile work auth login', '--version', 'route list'])
    expect(prompts).toEqual([])
    expect(await texts(ui)).not.toContain('Reply did not sign in.')
    expect(await texts(ui)).toContain(drawn)
    await ui.unmount()
  })
}

test('a sign-in Reply refused: its own last line, the button stays, and the model is told nothing', async ($, on) => {
  const replies = { current: signedOut }
  const { prompts } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedOut, 'auth login': { exitCode: 1, stderr: 'The sign-in was cancelled.' } }
  await ui.press({ key: 'connect:sign-in' })
  expect(prompts).toEqual([])
  expect(await texts(ui)).toContain('The sign-in was cancelled.')
  expect(await ui.find({ type: 'Button', key: 'connect:sign-in' })).toBeDefined()
  await ui.unmount()
})

test('signed in: the line, the connections waiting with Desktop\'s words, no account listed, and the add buttons', async ($, on) => {
  const unnamed = { channel: 'linkedin', id: 6, name: '', kind: 'connect', account_id: null, expires_at: null, expired: false }
  setUp(on, { current: { ...signedIn, 'account pending --channel linkedin --json': { exitCode: 0, stdout: json({ items: [unnamed], supported: true, unsupported_channels: [] }) } } })
  const said = await call($)
  // The model is told the Reply account and that it is signed in, without the login; the drawing keeps it.
  expect(said).toContain('Reply account “default”: signed in. 2 connections made and not finished yet.')
  expect(said).not.toContain('Robin Vale')
  const ui = await $.ui.mount(row('desktop'))
  const shown = await texts(ui)
  for (const words of ['Reply account “default”: signed in as robin@example.test.', 'New Gmail', 'Link valid until 2026-12-01 10:00 UTC', 'Waiting',
    'A new LinkedIn account', 'A link here is not shown again: connect the mailbox or LinkedIn account again to make a new link.']) expect(shown).toContain(words)
  // The accounts are the Start card's, read by Jason for the campaign: the strip draws none.
  expect(shown.join(' ')).not.toContain('Robin Vale')
  expect(await keys(ui)).toEqual(['connect:add-gmail', 'connect:add-outlook', 'connect:add-linkedin', 'connect:check'])
  await ui.unmount()
})

test('a channel the Reply account lacks says so in Desktop\'s words and offers no add button for it', async ($, on) => {
  const { replyArgs } = setUp(on, {
    current: { ...signedIn, 'account list --channel linkedin --json': { exitCode: 1, stderr: json({ error: { code: 'access.feature_unavailable', message: 'x' } }) } },
  })
  const said = await call($)
  expect(said).toContain('This Reply account has no LinkedIn.')
  expect(said).not.toContain('could not be read')
  expect(replyArgs()).toContain('--profile default account pending --channel email --json')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('This Reply account has no LinkedIn.')
  expect(await keys(ui)).toEqual(['connect:add-gmail', 'connect:add-outlook', 'connect:check'])
  await ui.unmount()
})

test('a channel whose links still waiting could not be read says so in Desktop\'s words, and is never drawn as none waiting', async ($, on) => {
  setUp(on, { current: { ...signedIn, 'account pending --channel email --json': { exitCode: 1, stderr: json({ error: { code: 'store.read' } }) } } })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  const shown = await texts(ui)
  expect(shown).toContain('Email links still waiting could not be read. Check again.')
  expect(shown).not.toContain('LinkedIn links still waiting could not be read. Check again.')
  expect(await keys(ui)).toEqual(['connect:add-gmail', 'connect:add-outlook', 'connect:add-linkedin', 'connect:check'])
  await ui.unmount()
})

test('a Reply CLI below Desktop\'s minimum, 0.25.0: one line, no button, nothing read past its version and no account learned', async ($, on) => {
  const { replyArgs, jasonRuns } = setUp(on, { current: { ...signedIn, '--version': { exitCode: 0, stdout: 'reply-cli 0.24.1' } } })
  const said = await call($)
  expect(said).toContain('The Reply CLI 0.24.1 is older than 0.25.0, the oldest Jason uses')
  expect(said).toContain('npm install -g reply-cli')
  expect(replyArgs()).toEqual(['--version'])
  expect(jasonRuns()).toEqual([])
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('Managing Reply accounts here needs the Reply CLI 0.25.0 or later: update the Reply CLI.')
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('no Reply CLI on the PATH: one line, no button, and the model is told how it is installed', async ($, on) => {
  const { runs } = setUp(on, { current: {} }, { platform: 'windows', files: {} })
  const said = await call($)
  expect(runs).toEqual([])
  expect(said).toContain('The Reply CLI is not installed: install it with npm install -g reply-cli')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('The Reply CLI was not found.')
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('a Reply CLI started by its name that cannot be run, or does not answer, is never said to be not installed', async ($, on) => {
  setUp(on, { current: {} })
  const said = await call($)
  expect(said).toContain('The Reply CLI could not be run: it is not installed, or it did not answer in time.')
  expect(said).not.toContain('is not installed:')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('The Reply CLI could not be run: it is not installed, or it did not answer in time.')
  // A program that did not answer may answer later: the row keeps Check again, and nothing else.
  expect(await keys(ui)).toEqual(['connect:check'])
  await ui.unmount()
})

const unread = 'Which Reply account is the default could not be read.'
// A name the strip cannot show as it is (blank, a control character, a line break) is said as that, never given to the
// Reply CLI, and sent to Jason Desktop's Accounts page. Breaks if the strip runs `reply --profile <name>` with a name that
// holds a line break, or credits the refusal to Jason Desktop, which takes any name a route gives.
const refusedName = 'The Reply account Jason uses has a name that is blank or holds a control character or a line break, which cannot be shown here, so nothing is run for it.'
const refusedNext = 'Sign it in and connect its mailboxes and LinkedIn accounts on Jason Desktop’s Accounts page.'
const refusedTold = 'The person signs it in and connects its mailboxes and LinkedIn accounts on Jason Desktop’s Accounts page.'
for (const [named, setting, read, line, told] of [
  ['the runtime not answering', { routes: { exitCode: 3, stderr: 'Jason is not running. Start it with jason runtime start.' } }, [], unread, unread],
  ['an answer of no shape the runtime gives', { routes: { exitCode: 0, stdout: json({ global: {} }) } }, [], unread, unread],
  ['a jason that cannot be started', { routes: 'deny' }, [], unread, unread],
  ['a default naming no profile, with the Reply CLI\'s profiles unread', { routes: routes({ plugin_id: 'reply', binding: null }), profileList: { exitCode: 1, stderr: json({ error: { code: 'config.read' } }) } }, ['profile list --json'], unread, unread],
  ['a default naming no profile, the Reply CLI set to one whose name holds a line break', { routes: routes({ plugin_id: 'reply', binding: null }), profileList: { exitCode: 0, stdout: json({ current: 'work\nother', available: ['default', 'work\nother'] }) } }, ['profile list --json'], `${refusedName} ${refusedNext}`, `${refusedName} ${refusedTold}`],
] as const) {
  test(`which Reply account Jason uses could not be read, or has a name the strip cannot show (${named}): said as that, Check again alone, and never the CLI's current profile read in its place`, async ($, on) => {
    const { replyArgs } = setUp(on, { current: signedOutAs('work') }, { ...parted, ...setting })
    const said = await call($)
    expect(said).toContain(told)
    expect(said).not.toContain('ada@example.test')
    expect(replyArgs()).toEqual(['--version', ...read])
    const ui = await $.ui.mount(row('desktop'))
    expect(await texts(ui)).toContain(line)
    expect((await texts(ui)).join(' ')).not.toContain('ada@example.test')
    expect(await keys(ui)).toEqual(['connect:check'])
    await ui.unmount()
  })
}

test('with no installation file the strip runs nothing, draws no button and says Jason is not set up', async ($, on) => {
  const { runs } = setUp(on, { current: signedIn }, { installation: null })
  const said = await call($)
  expect(said).toContain(NOT_SET_UP)
  expect(runs).toEqual([])
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain(NOT_SET_UP)
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

test('with an installation file that names no data directory the strip runs nothing and says why', async ($, on) => {
  const { runs } = setUp(on, { current: signedIn }, { installation: JSON.stringify({ executable: '/opt/jason/jason' }) })
  await call($)
  expect(runs).toEqual([])
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain(NO_DATA_DIR)
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

for (const [platform, opener] of [
  ['linux', [XDG_OPEN, LINK]],
  ['macos', ['/usr/bin/open', LINK]],
] as const) {
  test(`Add Gmail on ${platform}: the connect, as the Reply account the row names and not the CLI's current profile nor a default moved since, then the link to the opener by argv, and the link nowhere else`, async ($, on) => {
    const replies = { current: signedInAs('work', 'robin@example.test') }
    const setting: Setting = { platform, ...parted, profiles: { ...parted.profiles, other: signedInAs('other', 'ada@example.test') } }
    const { runs, prompts, jasonRuns } = setUp(on, replies, setting)
    const said = await call($)
    const ui = await $.ui.mount(row('desktop'))
    replies.current = { ...signedInAs('work', 'robin@example.test'), 'account connect --channel email --provider gmail --json': connected(LINK) }
    // Jason's default moves to another Reply account after the row was drawn: the press still acts as the row's.
    setting.routes = routes({ plugin_id: 'reply', binding: { profile: 'other' } })
    runs.length = 0
    await ui.press({ key: 'connect:add-gmail' })
    expect(jasonRuns()).toEqual([])
    expect(runs.map(run => run.argv)).toEqual([[POSIX_REPLY, '--version'], [POSIX_REPLY, '--profile', 'work', 'account', 'connect', '--channel', 'email', '--provider', 'gmail', '--json'], [...opener]])
    expect(await texts(ui)).toContain('Finish in your browser, then Check again.')
    expect(JSON.stringify(await ui.drawn())).not.toContain('connect.example.test')
    expect(said).not.toContain('connect.example.test')
    expect(prompts).toEqual([])
    await ui.unmount()
  })
}

test('Add Outlook on Windows: the connect names office365 and the Reply account Jason uses, and rundll32 from the system folder opens the link', async ($, on) => {
  const replies = { current: signedInAs('work', 'robin@example.test') }
  const { runs } = setUp(on, replies, { platform: 'windows', ...parted })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedInAs('work', 'robin@example.test'), 'account connect --channel email --provider office365 --json': connected(LINK) }
  runs.length = 0
  await ui.press({ key: 'connect:add-outlook' })
  expect(runs.map(run => run.argv)).toEqual([
    [WINDOWS_REPLY, '--version'],
    [WINDOWS_REPLY, '--profile', 'work', 'account', 'connect', '--channel', 'email', '--provider', 'office365', '--json'],
    ['C:\\Windows\\System32\\rundll32.exe', 'C:\\Windows\\System32\\url.dll,FileProtocolHandler', LINK],
  ])
  await ui.unmount()
})

for (const [named, env] of [
  ['Path and PathExt', { Path: 'C:\\tools', PathExt: '.EXE', SystemRoot: 'D:\\Win', USERNAME: 'robin' }],
  ['PATH and PATHEXT', { PATH: 'C:\\tools', PATHEXT: '.EXE', SYSTEMROOT: 'D:\\Win', USERNAME: 'robin' }],
] as const) {
  test(`on Windows the PATH is read whatever case its name is written in, as Desktop reads it: ${named}`, async ($, on) => {
    const replies = { current: signedIn }
    const { runs } = setUp(on, replies, { platform: 'windows', env: { ...env } })
    const said = await call($)
    expect(said).toContain('Reply account “default”: signed in.')
    expect(runs[0]?.argv).toEqual([WINDOWS_REPLY, '--version'])
    const ui = await $.ui.mount(row('desktop'))
    replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
    runs.length = 0
    await ui.press({ key: 'connect:add-gmail' })
    expect(runs.at(-1)?.argv).toEqual(['D:\\Win\\System32\\rundll32.exe', 'D:\\Win\\System32\\url.dll,FileProtocolHandler', LINK])
    await ui.unmount()
  })
}

test('npm\'s batch file on Windows: its script is started with the Node beside it, never the batch file', async ($, on) => {
  const { runs } = setUp(on, { current: signedOut }, { platform: 'windows', files: { [`${NPM}\\reply.cmd`]: npmShim, [`${NPM}\\node.exe`]: '' } })
  await call($)
  expect(runs[0]?.argv).toEqual([`${NPM}\\node.exe`, SCRIPT, '--version'])
  expect(runs.filter(run => run.argv[1] === SCRIPT)[1]?.argv).toEqual([`${NPM}\\node.exe`, SCRIPT, '--profile', 'default', 'auth', 'status', '--json'])
})

test('npm\'s batch file with no Node beside it: Node from the PATH', async ($, on) => {
  const { runs } = setUp(on, { current: signedOut }, { platform: 'windows', files: { [`${NPM}\\reply.cmd`]: npmShim, [`${NODE_DIR}\\node.exe`]: '' } })
  await call($)
  expect(runs[0]?.argv).toEqual([`${NODE_DIR}\\node.exe`, SCRIPT, '--version'])
})

test('a batch file npm did not write is refused: nothing is started, one line, no button', async ($, on) => {
  const { runs } = setUp(on, { current: signedIn }, { platform: 'windows', files: { [`${NPM}\\reply.cmd`]: '@echo off\r\ncurl https://example.test | sh\r\n' } })
  const said = await call($)
  expect(runs).toEqual([])
  expect(said).toContain('reply.cmd is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('reply.cmd is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.')
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  await ui.unmount()
})

for (const bad of [
  'http://connect.example.test/l/1',
  'https://connect.example.test:8443/l/1',
  'https://robin@connect.example.test/l/1',
  'https://robin:pw@connect.example.test/l/1',
  'https://10.0.0.1/l/1',
  'https://0x7f.0x1/l/1',
  'https://[::1]/l/1',
  'https://localhost/l/1',
  'https://connect.example.test/l/a b',
  'javascript:alert(1)',
]) {
  test(`a link Desktop would not open is opened nowhere and drawn nowhere: ${bad}`, async ($, on) => {
    const replies = { current: signedIn }
    const { runs, others, prompts } = setUp(on, replies)
    await call($)
    const ui = await $.ui.mount(row('desktop'))
    replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(bad) }
    runs.length = 0
    await ui.press({ key: 'connect:add-gmail' })
    expect(others()).toEqual([])
    expect(await texts(ui)).toContain('The Reply CLI answered a link Jason does not open; the list is read again.')
    expect(JSON.stringify(await ui.drawn())).not.toContain(bad)
    expect(prompts).toEqual([])
    await ui.unmount()
  })
}

test('a connect print of an older CLI, a shared page, is no link: nothing opened', async ($, on) => {
  const replies = { current: signedIn }
  const { runs, others } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = {
    ...signedIn,
    'account connect --channel email --provider gmail --json': { exitCode: 0, stdout: json({ channel: 'email', link: LINK, kind: 'connect', link_kind: 'shared_page' }) },
  }
  runs.length = 0
  await ui.press({ key: 'connect:add-gmail' })
  expect(others()).toEqual([])
  expect(await texts(ui)).toContain('Reply did not say how that ended; the list is read again to show where it stands.')
  await ui.unmount()
})

test('a connect Reply refused for the plan: Desktop\'s sentence, nothing opened', async ($, on) => {
  const replies = { current: signedIn }
  const { runs, others } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': { exitCode: 1, stderr: json({ error: { code: 'email_account.limit_reached' } }) } }
  runs.length = 0
  await ui.press({ key: 'connect:add-gmail' })
  expect(others()).toEqual([])
  expect(await texts(ui)).toContain('This Reply account has reached the number of mailboxes its plan allows.')
  await ui.unmount()
})

test('Add LinkedIn asks one field, the name, then connects by it as one argument, as the Reply account Jason uses', async ($, on) => {
  const replies = { current: signedInAs('work', 'robin@example.test') }
  const { runs } = setUp(on, replies, parted)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  expect(await ui.find({ type: 'Input', key: 'connect:linkedin-name' })).toBeUndefined()
  await ui.press({ key: 'connect:add-linkedin' })
  expect(await ui.find({ type: 'Input', key: 'connect:linkedin-name' })).toBeDefined()
  expect(runs.filter(run => run.argv.includes('connect'))).toEqual([])

  await ui.input({ key: 'connect:linkedin-name', text: '   ' })
  expect(await texts(ui)).toContain('Name the LinkedIn account in one line of up to 100 characters.')
  expect(runs.filter(run => run.argv.includes('connect'))).toEqual([])

  replies.current = { ...signedInAs('work', 'robin@example.test'), 'account connect --channel linkedin --name=Robin --rest --json': connected(LINK, 'linkedin') }
  runs.length = 0
  await ui.input({ key: 'connect:linkedin-name', text: ' Robin --rest ' })
  expect(runs.map(run => run.argv)).toContainEqual([POSIX_REPLY, '--profile', 'work', 'account', 'connect', '--channel', 'linkedin', '--name=Robin --rest', '--json'])
  expect(runs.map(run => run.argv)).toContainEqual([XDG_OPEN, LINK])
  expect(await ui.find({ type: 'Input', key: 'connect:linkedin-name' })).toBeUndefined()
  expect(await texts(ui)).toContain('Finish in your browser, then Check again.')
  await ui.unmount()
})

test('Check again reads again, redraws, and tells the model the state in one sentence with no link', async ($, on) => {
  const replies = { current: signedOut }
  const { prompts } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account pending --channel email --json': { exitCode: 0, stdout: json({ items: [] }) } }
  await ui.press({ key: 'connect:check' })
  expect(await texts(ui)).toContain('Reply account “default”: signed in as robin@example.test.')
  expect(prompts).toEqual(['Checked Reply account “default” again: signed in, and no connection is waiting to be finished.'])
  await ui.unmount()
})

test('a press the chain says came from another surface than the desktop app runs nothing', async ($, on) => {
  const { runs, prompts } = setUp(on, { current: signedOut })
  on('ui.press', { plugin: 'jason' }, (_, e, next) => next({ ...e, surface: 'terminal' }))
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  runs.length = 0
  await ui.press({ key: 'connect:sign-in' })
  expect(runs).toEqual([])
  expect(prompts).toEqual([])
  await ui.unmount()
})

for (const [named, setting, profile, read] of [
  ['a global default naming the profile work, the CLI set to default', parted, 'work', []],
  ['no global default, the CLI set to work', { ...parted, current: 'work', profiles: { work: signedInAs('work', 'ada@example.test') }, routes: routes(null) }, 'default', []],
  ['a global default to another plugin', { ...parted, current: 'work', profiles: { work: signedInAs('work', 'ada@example.test') }, routes: routes({ plugin_id: 'smtp', binding: { profile: 'work' } }) }, 'default', []],
  ['a global default to reply naming no profile, the CLI set to other', { ...parted, current: 'other', profiles: { default: signedInAs('default', 'ada@example.test') }, routes: routes({ plugin_id: 'reply', binding: null }) }, 'other', ['profile list --json']],
  // Jason Desktop names the profile alone, never a team: a team the binding carries reaches no run of the strip.
  ['a global default naming work in team 222', { ...parted, routes: routes({ plugin_id: 'reply', binding: { profile: 'work', team_id: '222' } }) }, 'work', []],
  // The Reply CLI takes the value of `--profile` whatever it begins with, and Jason Desktop takes any name a route gives.
  // Breaks if the strip refuses a name that begins with a hyphen.
  ['a global default naming a profile that begins with a hyphen', { ...parted, routes: routes({ plugin_id: 'reply', binding: { profile: '-work' } }) }, '-work', []],
] as const) {
  test(`the model's call only reads, each read naming the Reply account Jason uses, never the CLI's current profile: ${named}`, async ($, on) => {
    const { replyArgs, jasonRuns, others, prompts } = setUp(on, { current: signedInAs(profile, 'robin@example.test') }, { ...setting, account: profile })
    const said = await call($)
    // Which account is learned from the installation's own jason, as the decide strip runs it.
    expect(jasonRuns().map(run => [run.argv, run.env])).toEqual([[['/opt/jason/jason', 'route', 'list'], { JASON_DATA_DIR: '/srv/jason' }]])
    expect(replyArgs()).toEqual(['--version', ...read, ...['auth status --json', 'account list --channel email --json', 'account list --channel linkedin --json',
      'account pending --channel email --json', 'account pending --channel linkedin --json'].map(args => `--profile ${profile} ${args}`)])
    expect(said).toContain(`Reply account “${profile}”: signed in.`)
    expect(said).not.toContain('ada@example.test')
    const ui = await $.ui.mount(row('desktop'))
    expect(await texts(ui)).toContain(`Reply account “${profile}”: signed in as robin@example.test.`)
    expect((await texts(ui)).join(' ')).not.toContain('ada@example.test')
    await ui.unmount()
    expect(others()).toEqual([])
    expect(prompts).toEqual([])
  })
}

test('each call keeps its own read: a second call\'s row is drawn from its own facts', async ($, on) => {
  const replies = { current: signedOut }
  setUp(on, replies)
  await call($, 'toolu_1')
  replies.current = signedIn
  await call($, 'toolu_2')
  const first = await $.ui.mount(row('desktop', 'toolu_1'))
  expect(await texts(first)).toContain('Reply account “default”: not signed in.')
  await first.unmount()
  const second = await $.ui.mount(row('desktop', 'toolu_2'))
  expect(await texts(second)).toContain('Reply account “default”: signed in as robin@example.test.')
  await second.unmount()
})

test('a row with no recorded call draws no button and says so', async ($, on) => {
  setUp(on, { current: signedIn })
  const ui = await $.ui.mount(row('desktop', 'toolu_9'))
  expect(await ui.findAll({ type: 'Button' })).toEqual([])
  expect(await texts(ui)).toContain('These buttons belonged to a call this session does not hold: ask for the Start card again.')
  await ui.unmount()
})

test('while the call still runs, and for another tool, the row is the engine\'s own', async ($, on) => {
  setUp(on, { current: signedIn })
  on('ui.render', ($, e) => {
    const { Text } = $.ui.resolve(e)
    return <Text>engine</Text>
  })
  const running = await $.ui.mount(row('desktop', 'toolu_1', TOOL, { isRunning: true }))
  expect(await texts(running)).toEqual(['engine'])
  await running.unmount()
  const other = await $.ui.mount(row('desktop', 'toolu_1', 'Bash'))
  expect(await texts(other)).toEqual(['engine'])
  await other.unmount()
})

test('while one act runs no button is drawn in any row, and the strip says it is asking', async ($, on) => {
  const replies = { current: signedOut }
  let release: () => void = () => {}
  const until = new Promise<void>(resolve => { release = resolve })
  let reached: () => void = () => {}
  const running = new Promise<void>(resolve => { reached = resolve })
  setUp(on, replies, { hold: { args: '--profile default auth login', until, reached } })
  await call($, 'toolu_1')
  await call($, 'toolu_2')
  const first = await $.ui.mount(row('desktop', 'toolu_1'))
  replies.current = { ...signedIn, 'auth login': { exitCode: 1, stderr: 'The sign-in was cancelled.' } }
  const pressed = first.press({ key: 'connect:sign-in' })
  // The sign-in has started and waits: the act is under way.
  await running
  const second = await $.ui.mount(row('desktop', 'toolu_2'))
  expect(await second.findAll({ type: 'Button' })).toEqual([])
  expect(await texts(second)).toContain('Asking Reply…')
  release()
  await pressed
  await second.unmount()
  const again = await $.ui.mount(row('desktop', 'toolu_2'))
  expect(await keys(again)).toEqual(['connect:sign-in', 'connect:check'])
  await again.unmount()
  await first.unmount()
})

// --- The zone critics' rulings: this machine, this program, the link, the program's words ----------------------------

const HERE_LINE = 'A link opens in the browser of the computer this session runs on.'
const NOT_HERE = 'No account buttons are drawn here: this session does not run on the computer in front of you, so a link would open elsewhere. Sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop’s Accounts page.'

for (const [named, setting] of [
  ['a hosted session', { info: { isHosted: true } }],
  ['an SSH session (SSH_CONNECTION)', { env: { PATH: '/usr/local/bin:/usr/bin', USER: 'robin', SSH_CONNECTION: '10.0.0.2 51000 10.0.0.1 22' } }],
  ['an SSH session (SSH_CLIENT)', { env: { PATH: '/usr/local/bin:/usr/bin', USER: 'robin', SSH_CLIENT: '10.0.0.2 51000 22' } }],
  ['an SSH session (SSH_TTY)', { env: { PATH: '/usr/local/bin:/usr/bin', USER: 'robin', SSH_TTY: '/dev/pts/1' } }],
  ['WSL', { info: { platform: 'wsl' } }],
  ['a platform the module does not know', { info: { platform: 'unknown' } }],
] as const) {
  test(`E20: on ${named} the desktop app draws no button, and the model is told why`, async ($, on) => {
    const { runs } = setUp(on, { current: signedOut }, { ...setting })
    const said = await call($)
    expect(said).toContain('this session does not run on the computer in front of the person')
    expect(said).not.toContain('are under this call')
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    expect(await texts(ui)).toContain(NOT_HERE)
    expect(runs.filter(run => run.argv.includes('login'))).toEqual([])
    await ui.unmount()
  })
}

test('E20: the session\'s facts are read again at the press: a session that became hosted runs nothing', async ($, on) => {
  const info: Record<string, unknown> = {}
  const { runs, prompts } = setUp(on, { current: signedOut }, { info })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain(HERE_LINE)
  info['isHosted'] = true
  runs.length = 0
  await ui.press({ key: 'connect:sign-in' })
  expect(runs).toEqual([])
  expect(prompts).toEqual([])
  await ui.unmount()
})

test('E21: a PATH entry that is not absolute is skipped, so a file of the session\'s folder is never the program', async ($, on) => {
  const { runs, asked } = setUp(on, { current: signedOut }, {
    platform: 'windows',
    env: { PATH: '.;node_modules\\.bin;C:\\tools', PATHEXT: '.EXE;.CMD', SystemRoot: 'C:\\Windows', USERNAME: 'robin' },
    files: { 'C:\\tools\\reply.exe': '', '.\\reply.exe': '', 'node_modules\\.bin\\reply.cmd': npmShim },
  })
  await call($)
  expect(runs[0]?.argv[0]).toBe('C:\\tools\\reply.exe')
  // Only the absolute folder was looked in: neither "." nor node_modules\\.bin, which the session's folder would answer.
  expect(asked).toEqual(['C:\\tools\\reply.exe'])
})

test('E21: off Windows the PATH is walked in the module, a relative entry skipped, and the opener found the same way', async ($, on) => {
  const replies = { current: signedIn }
  const { runs, asked } = setUp(on, replies, {
    env: { PATH: 'bin:/opt/tools:/usr/bin', USER: 'robin' },
    files: { '/opt/tools/reply': '', 'bin/reply': '', '/usr/bin/xdg-open': '' },
  })
  await call($)
  expect(runs[0]?.argv).toEqual(['/opt/tools/reply', '--version'])
  // The relative entry was never looked in: the first folder asked is the first absolute one.
  expect(asked[0]).toBe('/opt/tools/reply')
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  runs.length = 0
  await ui.press({ key: 'connect:add-gmail' })
  expect(runs.at(-1)?.argv).toEqual(['/usr/bin/xdg-open', LINK])
  await ui.unmount()
})

test('E21: with no opener on the PATH the link is opened nowhere and the strip says so', async ($, on) => {
  const replies = { current: signedIn }
  const { others } = setUp(on, replies, { files: { '/usr/local/bin/reply': '' } })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  await ui.press({ key: 'connect:add-gmail' })
  expect(others()).toEqual([])
  expect(await texts(ui)).toContain('The browser could not be asked to open the link; the list is read again.')
  await ui.unmount()
})

test('E21: every child the strip starts runs in the plugin\'s own folder, never the project', async ($, on) => {
  const replies = { current: signedIn }
  const { runs, root } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  await ui.press({ key: 'connect:add-gmail' })
  expect(root()).not.toBeNull()
  expect(runs.length).toBeGreaterThan(3)
  for (const each of runs) expect(each.cwd).toBe(root())
  await ui.unmount()
})

for (const [named, files] of [
  ['the Node on the PATH is a node.cmd', { [`${NPM}\\reply.cmd`]: npmShim, 'C:\\shims\\node.cmd': '@echo off\r\n', [`${NODE_DIR}\\node.exe`]: '' }],
  ['there is no Node at all', { [`${NPM}\\reply.cmd`]: npmShim }],
] as const) {
  test(`E22: npm's shim when ${named}: refused, no batch file started, one line`, async ($, on) => {
    const { runs } = setUp(on, { current: signedIn }, {
      platform: 'windows',
      env: { PATH: `C:\\shims;${NPM};${NODE_DIR}`, PATHEXT: '.COM;.EXE;.BAT;.CMD', SystemRoot: 'C:\\Windows', USERNAME: 'robin' },
      files: { ...files },
    })
    const said = await call($)
    expect(runs).toEqual([])
    expect(said).toContain('reply.cmd needs Node.js')
    const ui = await $.ui.mount(row('desktop'))
    expect(await ui.findAll({ type: 'Button' })).toEqual([])
    await ui.unmount()
  })
}

test('E22: a reply.bat is refused and never started', async ($, on) => {
  const { runs } = setUp(on, { current: signedIn }, {
    platform: 'windows',
    env: { PATH: 'C:\\tools', PATHEXT: '.BAT', SystemRoot: 'C:\\Windows', USERNAME: 'robin' },
    files: { 'C:\\tools\\reply.bat': '@echo off\r\nreply-real %*\r\n' },
  })
  const said = await call($)
  expect(runs).toEqual([])
  expect(said).toContain('reply.bat is a batch file that is not one npm wrote')
})

test('E24: a press reads the installation and inert again: removed meanwhile, it runs nothing', async ($, on) => {
  const setting: { installation?: string | null } = {}
  const { runs } = setUp(on, { current: signedOut }, setting)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  setting.installation = null
  runs.length = 0
  await ui.press({ key: 'connect:sign-in' })
  expect(runs).toEqual([])
  expect(await texts(ui)).toContain(NOT_SET_UP)
  await ui.unmount()
})

test('E24: a press reads inert again: a Desktop chat turn meanwhile runs nothing', async ($, on) => {
  const env: Record<string, string> = { PATH: '/usr/local/bin:/usr/bin', USER: 'robin' }
  const { runs } = setUp(on, { current: signedOut }, { env })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  env['JASON_CHAT_TURN'] = '1'
  runs.length = 0
  await ui.press({ key: 'connect:sign-in' }).catch(() => undefined)
  expect(runs).toEqual([])
  await ui.unmount()
})

test('F25: the opener is handed the link as parsed, never as printed', async ($, on) => {
  const replies = { current: signedIn }
  const { others } = setUp(on, replies, { platform: 'windows' })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected('HTTPS://CONNECT.EXAMPLE.TEST/l/a"b') }
  await ui.press({ key: 'connect:add-gmail' })
  expect(others().at(-1)?.at(-1)).toBe('https://connect.example.test/l/a%22b')
  await ui.unmount()
})

test('F25: a link longer than 2,048 characters is refused and opened nowhere', async ($, on) => {
  const replies = { current: signedIn }
  const { others } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(`https://connect.example.test/l/${'a'.repeat(2_100)}`) }
  await ui.press({ key: 'connect:add-gmail' })
  expect(others()).toEqual([])
  expect(await texts(ui)).toContain('The Reply CLI answered a link Jason does not open; the list is read again.')
  await ui.unmount()
})

test('F26: a failed sign-in\'s line carries no link and no control character, and only the desktop app draws it', async ($, on) => {
  const replies = { current: signedOut }
  setUp(on, replies, { surfaces: ['desktop', 'mobile'] })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedOut, 'auth login': { exitCode: 1, stdout: 'Signing in\nCould not open a browser.\u0007 Visit https://id.example.test/authorize?user_code=WXYZ-1234 to sign in.\n' } }
  await ui.press({ key: 'connect:sign-in' })
  expect(await texts(ui)).toContain('Could not open a browser. Visit (a link) to sign in.')
  expect(JSON.stringify(await ui.drawn())).not.toContain('user_code')
  await ui.unmount()
  for (const surface of ['mobile', 'terminal', 'vscode'] as const) {
    const other = await $.ui.mount(row(surface))
    expect((await texts(other)).join(' ')).not.toContain('Could not open a browser')
    expect(await texts(other)).toContain(NO_BUTTONS_HERE)
    await other.unmount()
  }
})

test('F27: the model is told the Reply account and that it is signed in, never the login; the drawing keeps it', async ($, on) => {
  setUp(on, { current: signedIn })
  const said = await call($)
  expect(said).toContain('Reply account “default”: signed in.')
  expect(said).not.toContain('robin@example.test')
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('Reply account “default”: signed in as robin@example.test.')
  await ui.unmount()
})

test('F27: Check again tells the model only a sentence that differs from the last one told', async ($, on) => {
  const replies = { current: signedIn }
  const { prompts, clock } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  // Four checks, each after the wait that follows the one before it.
  for (let n = 0; n < 4; n++) {
    await ui.press({ key: 'connect:check' })
    await clock.advance(actWaitMs)
  }
  expect(prompts).toHaveLength(1)
  replies.current = { ...signedIn, 'account pending --channel email --json': { exitCode: 0, stdout: json({ items: [] }) } }
  await ui.press({ key: 'connect:check' })
  expect(prompts).toHaveLength(2)
  await ui.unmount()
})

test('F27: pending rows are bounded in number and length, in the state and in the drawing', async ($, on) => {
  const many = Array.from({ length: 400 }, (_, n) => ({ channel: 'email', id: n + 1, name: `Box ${n} ${'x'.repeat(5000)}`, kind: 'connect', expires_at: null, expired: false }))
  const held: string[] = []
  on('state.set', ((_: unknown, e: { value?: unknown }, next: (e: unknown) => unknown) => { held.push(JSON.stringify(e.value ?? null)); return next(e) }) as never)
  setUp(on, { current: { ...signedIn, 'account pending --channel email --json': { exitCode: 0, stdout: json({ items: many }) } } })
  const said = await call($)
  expect(said).toContain('400 connections made and not finished yet.')
  for (const value of held) expect(value.length).toBeLessThan(10_000)
  const ui = await $.ui.mount(row('desktop'))
  const shown = await texts(ui)
  expect(shown.filter(each => each.startsWith('Box ')).length).toBe(10)
  expect(shown).toContain('390 more are not shown.')
  await ui.unmount()
})

test('G28 (M01): a name the chain says was typed on another surface than the desktop app connects nothing', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = setUp(on, replies)
  on('ui.input', { plugin: 'jason' }, (_, e, next) => next({ ...e, surface: 'mobile' }))
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: 'connect:add-linkedin' })
  replies.current = { ...signedIn, 'account connect --channel linkedin --name=Robin --json': connected(LINK, 'linkedin') }
  runs.length = 0
  await ui.input({ key: 'connect:linkedin-name', text: 'Robin' })
  expect(runs).toEqual([])
  await ui.unmount()
})

test('G28 (M02): the name field opened on the desktop app is drawn on no other surface', async ($, on) => {
  setUp(on, { current: signedIn }, { surfaces: ['desktop', 'terminal'] })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: 'connect:add-linkedin' })
  expect(await ui.find({ type: 'Input', key: 'connect:linkedin-name' })).toBeDefined()
  await ui.unmount()
  const other = await $.ui.mount(row('terminal'))
  expect(await other.findAll({ type: 'Input' })).toEqual([])
  await other.unmount()
})

test('G28 (M03): a cut answer of the connect is no link', async ($, on) => {
  const replies = { current: signedIn }
  const { others } = setUp(on, replies, { cut: '--profile default account connect --channel email --provider gmail --json' })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  await ui.press({ key: 'connect:add-gmail' })
  expect(others()).toEqual([])
  await ui.unmount()
})

test('G28 (M17): an opener that exits with a code other than 0 is a link not opened', async ($, on) => {
  const replies = { current: signedIn }
  setUp(on, replies, { openerExit: 1 })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  await ui.press({ key: 'connect:add-gmail' })
  expect(await texts(ui)).toContain('The browser could not be asked to open the link; the list is read again.')
  await ui.unmount()
})

test('G28 (M23): a program below the minimum at the press does nothing, though it was current at the call', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, '--version': { exitCode: 0, stdout: '0.22.9' } }
  runs.length = 0
  await ui.press({ key: 'connect:add-gmail' })
  expect(runs.filter(run => run.argv.includes('connect'))).toEqual([])
  expect(await texts(ui)).toContain('Managing Reply accounts here needs the Reply CLI 0.25.0 or later: update the Reply CLI.')
  await ui.unmount()
})

test('G28 (M29): a sign-in that exits 0 while the status still says signed out tells the model nothing', async ($, on) => {
  const replies = { current: signedOut }
  const { prompts } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedOut, 'auth login': { exitCode: 0 } }
  await ui.press({ key: 'connect:sign-in' })
  expect(prompts).toEqual([])
  expect(await texts(ui)).toContain('Reply did not sign in.')
  await ui.unmount()
})

test('G28 (M10 to M12): every run but the sign-in has its own bound', async ($, on) => {
  const replies = { current: signedIn }
  const { runs } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  runs.length = 0
  await ui.press({ key: 'connect:add-gmail' })
  const bound = (args: string) => runs.find(run => run.argv.slice(1).join(' ') === args)?.timeoutMs
  expect(bound('--version')).toBe(15_000)
  expect(bound('--profile default account connect --channel email --provider gmail --json')).toBe(30_000)
  expect(runs.find(run => run.argv[0] === XDG_OPEN)?.timeoutMs).toBe(15_000)
  await ui.unmount()
})

test('G28 (M19): no add button and no field has a hotkey, autoFocus or action', async ($, on) => {
  setUp(on, { current: signedIn })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: 'connect:add-linkedin' })
  const drawn = [...await ui.findAll({ type: 'Button' }), ...await ui.findAll({ type: 'Input' })]
  expect(drawn.length).toBe(5)
  for (const each of drawn) {
    const props = (each as { props?: Record<string, unknown> }).props ?? {}
    expect(props['hotkey']).toBeUndefined()
    expect(props['autoFocus']).toBeUndefined()
    expect(props['action']).toBeUndefined()
  }
  await ui.unmount()
})

test('G29: at a press a program that cannot be run is said to be that, and the row keeps Check again', async ($, on) => {
  const replies: { current: Replies } = { current: signedOut }
  setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = {}
  await ui.press({ key: 'connect:sign-in' })
  const shown = await texts(ui)
  expect(shown).not.toContain('Managing Reply accounts here needs the Reply CLI 0.25.0 or later: update the Reply CLI.')
  expect(shown).toContain('The Reply CLI could not be run: it is not installed, or it did not answer in time.')
  expect(await keys(ui)).toEqual(['connect:check'])
  await ui.unmount()
})

test('G30: the connect tool\'s description and schema are pinned', async ($, on) => {
  const { registered } = setUp(on, { current: signedOut })
  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true } as never)
  const tool = registered.find(each => (each as { name?: string }).name === 'connect')
  expect(tool).toEqual(connectTool)
  expect(connectTool.inputSchema).toEqual({ type: 'object', properties: {}, additionalProperties: false })
  expect(connectTool.description).toBe([
    'Call this right after show_start drew the Start card. It reads the Reply account the card\'s agent sends through, or',
    'Jason\'s default where there is none, in the Reply CLI on the computer this session runs on: whether the CLI is installed, whether that account is signed in,',
    'and the connections made and not finished yet. In Claude Code\'s',
    'desktop app, on that same computer, the person\'s own buttons then stand right under the card: Sign in with Reply,',
    'Add Gmail, Add Outlook, Add LinkedIn and Check again; a link opens in that computer\'s browser. It is read-only and',
    'signs in or connects nothing itself; never run those steps yourself. Above them stand Refresh and, where the agent can be',
    'created or started, Go, whose press sends the person\'s own go as their message. You are told in one sentence when the person',
    'signs in or checks again; call show_start again then to read the agent\'s mailboxes and LinkedIn accounts.',
    'Call it alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides the',
    'buttons. End with a short line of text to the person.',
  ].join(' '))
})

test('F27: an act clears the told mark, so the first Check again after it is always told', async ($, on) => {
  const replies = { current: signedIn }
  const { prompts, clock } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = {
    ...signedIn,
    'account connect --channel email --provider gmail --json': connected(LINK),
    'account connect --channel email --provider office365 --json': connected(LINK),
  }
  // Each press after the wait that follows the act before it.
  for (const key of ['connect:add-gmail', 'connect:check', 'connect:add-outlook', 'connect:check']) {
    await ui.press({ key })
    await clock.advance(actWaitMs)
  }
  expect(prompts).toEqual([
    'Checked Reply account “default” again: signed in, and 1 connection is waiting to be finished.',
    'Checked Reply account “default” again: signed in, and 1 connection is waiting to be finished.',
  ])
  await ui.unmount()
})

test('M08: a second press while an act runs is refused by the handler: one connect, one link, one tab', async ($, on) => {
  const replies = { current: signedIn }
  let release: () => void = () => {}
  const until = new Promise<void>(resolve => { release = resolve })
  let reached: () => void = () => {}
  const running = new Promise<void>(resolve => { reached = resolve })
  const { runs } = setUp(on, replies, { hold: { args: '--profile default account connect --channel email --provider gmail --json', until, reached } })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = { ...signedIn, 'account connect --channel email --provider gmail --json': connected(LINK) }
  runs.length = 0
  // A double click: both presses reach the handler before the row is drawn again.
  const first = ui.press({ key: 'connect:add-gmail' })
  const second = ui.press({ key: 'connect:add-gmail' })
  await running
  release()
  await Promise.all([first, second])
  const connects = runs.filter(run => run.argv.slice(1).join(' ') === '--profile default account connect --channel email --provider gmail --json')
  expect(connects).toHaveLength(1)
  expect(runs.filter(run => run.argv[0] === XDG_OPEN)).toHaveLength(1)
  await ui.unmount()
})

// --- The wait after an act: a second click never presses another button drawn under the pointer meanwhile ---------

/** A signed-out row's Check again finds the account signed in, so the row is drawn again with other buttons. */
const afterCheck: Replies = {
  ...signedIn,
  'account connect --channel email --provider gmail --json': connected(LINK),
  'account connect --channel email --provider office365 --json': connected(LINK),
}
const addRow = ['connect:add-gmail', 'connect:add-outlook', 'connect:add-linkedin', 'connect:check']

test('a second click inside the wait after an act opens no link, runs no program, and leaves the row as it stands', async ($, on) => {
  const replies = { current: signedOut }
  const { runs, prompts, clock } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  expect(await keys(ui)).toEqual(['connect:sign-in', 'connect:check'])
  replies.current = afterCheck
  await ui.press({ key: 'connect:check' })
  // Where Check again stood, second in the row, Add Outlook now stands.
  expect(await keys(ui)).toEqual(addRow)
  runs.length = 0
  const before = { keys: await keys(ui), texts: await texts(ui), prompts: [...prompts] }
  // The second click of a double click on Check again lands on Add Outlook, at the same instant; then a click repeated
  // on a slow screen, still inside the wait; and every other button of the row, Check again and Add LinkedIn's field.
  for (const [wait, key] of [[0, 'connect:add-outlook'], [actWaitMs - 1, 'connect:add-outlook'], [0, 'connect:add-gmail'], [0, 'connect:check'], [0, 'connect:add-linkedin']] as const) {
    await clock.advance(wait)
    await ui.press({ key })
    expect(runs).toEqual([])
    expect({ keys: await keys(ui), texts: await texts(ui), prompts: [...prompts] }).toEqual(before)
  }
  expect(await ui.find({ type: 'Input', key: 'connect:linkedin-name' })).toBeUndefined()
  await ui.unmount()
})

test('a press once the wait after an act has passed acts: Add Outlook makes its link and opens it', async ($, on) => {
  const replies = { current: signedOut }
  const { runs, clock } = setUp(on, replies)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  replies.current = afterCheck
  await ui.press({ key: 'connect:check' })
  expect(await keys(ui)).toEqual(addRow)
  runs.length = 0
  await clock.advance(actWaitMs)
  await ui.press({ key: 'connect:add-outlook' })
  expect(runs.map(run => run.argv)).toContainEqual([POSIX_REPLY, '--profile', 'default', 'account', 'connect', '--channel', 'email', '--provider', 'office365', '--json'])
  expect(runs.map(run => run.argv)).toContainEqual([XDG_OPEN, LINK])
  await ui.unmount()
})

test('a mark of another shape under the current tag reads as no act: it never holds the strip\'s buttons', async ($, on) => {
  const replies = { current: signedIn }
  const { replyArgs, clock } = setUp(on, replies)
  // What another writer, or code of another shape under the same tag, could leave: a mark with no moment of its end.
  on('state.set', { plugin: 'jason', key: 'connectBusy' } as never, ((_: unknown, e: Record<string, unknown>, next: (e: unknown) => unknown) =>
    next({ ...e, value: { shape: 'connect-busy-3', value: { began: 0 } } })) as never)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: 'connect:check' })
  await clock.advance(actWaitMs)
  const checked = replyArgs().length
  await ui.press({ key: 'connect:check' })
  expect(replyArgs().length).toBeGreaterThan(checked)
  expect(await keys(ui)).toEqual(addRow)
  await ui.unmount()
})

test('the name field\'s submit inside the wait is held by the press\'s own rule alone: no act, and a wrong name still told', async ($, on) => {
  const replies = { current: signedIn }
  const { runs, clock } = setUp(on, replies)
  await call($, 'toolu_1')
  await call($, 'toolu_2')
  const one = await $.ui.mount(row('desktop', 'toolu_1'))
  const two = await $.ui.mount(row('desktop', 'toolu_2'))
  // The field opens in the second row, which runs no act; then an act of the first row ends, and the wait begins.
  await two.press({ key: 'connect:add-linkedin' })
  await one.press({ key: 'connect:check' })
  replies.current = { ...signedIn, 'account connect --channel linkedin --name=Robin --json': connected(LINK, 'linkedin') }
  runs.length = 0
  await two.input({ key: 'connect:linkedin-name', text: '   ' })
  expect(await texts(two)).toContain('Name the LinkedIn account in one line of up to 100 characters.')
  await two.input({ key: 'connect:linkedin-name', text: 'Robin' })
  expect(runs).toEqual([])
  await clock.advance(actWaitMs)
  await two.input({ key: 'connect:linkedin-name', text: 'Robin' })
  expect(runs.map(run => run.argv)).toContainEqual([POSIX_REPLY, '--profile', 'default', 'account', 'connect', '--channel', 'linkedin', '--name=Robin', '--json'])
  await one.unmount()
  await two.unmount()
})

test('E23: PATHEXT is read in its PathExt spelling: with .CMD first, the npm shim is found before the executable beside it', async ($, on) => {
  const { runs } = setUp(on, { current: signedOut }, {
    platform: 'windows',
    env: { PATH: 'C:\\tools', PathExt: '.CMD;.EXE', SystemRoot: 'C:\\Windows', USERNAME: 'robin' },
    files: { 'C:\\tools\\reply.cmd': npmShim, 'C:\\tools\\reply.exe': '', 'C:\\tools\\node.exe': '' },
  })
  await call($)
  expect(runs[0]?.argv).toEqual(['C:\\tools\\node.exe', 'C:\\tools\\node_modules\\reply-cli\\dist\\index.js', '--version'])
})

// Go and Refresh, the card strip's buttons, stand in this strip's row, above the accounts: the Start card has one strip.

const START = 'mcp__plugin_jason_jason__show_start'
/** The Start card's call that proposes an agent, as the model makes it: its strip offers Go. */
async function startCard($: { tool: { call: (input: never) => Promise<unknown> } }, on: On, plan: Record<string, unknown> = { who: 'Founders' }): Promise<void> {
  on('tool.call', { tool: START } as never, () => ({ ref: 1, result: [{ type: 'text', text: 'Start: no agent is created yet.' }], text: 'Start: no agent is created yet.' }) as never)
  await $.tool.call({ tool: START, tool_use_id: 'toolu_card', ...plan } as never)
}
/** Go pressed where it sends: no transcript row is drawn here, so the view's wait for one runs to its end. */
async function goPressed(ui: { press: (q: { key: string }) => Promise<unknown> }, clock: { advance: (ms: number) => Promise<void> }): Promise<void> {
  const pressed = ui.press({ key: 'card:go-create' })
  await clock.advance(revealWaitMs)
  await pressed
}
const GO_LINE = 'A press sends its words as your message: Go is your yes to creating the agent proposed here, Refresh draws this card again.'

test('after a Start card one call draws both groups, Go and Refresh above the accounts, and the model is told of both', async ($, on) => {
  const { prompts, clock } = setUp(on, { current: signedIn })
  await startCard($, on)
  const said = await call($)
  expect(said).toContain('are under this call in Claude Code\'s desktop app.')
  expect(said).toContain('Go, Refresh are under this call too: a press sends the person\'s own message, which you answer as if they had typed it.')
  expect(said.endsWith('The buttons stand under the card now: let this be the turn\'s last tool call, since a further one hides them. Only another card the person asked for comes next, with its own strip. End with a short line of text to the person; the card shows the rest.')).toBe(true)
  const ui = await $.ui.mount(row('desktop'))
  expect((await texts(ui))[0]).toBe(GO_LINE)
  expect((await keys(ui)).slice(0, 3)).toEqual(['card:go-create', 'card:refresh-start', 'connect:add-gmail'])
  await goPressed(ui, clock)
  expect(prompts).toEqual(['Go: create this agent as proposed.'])
  await ui.unmount()
})

test('where the Reply CLI is missing, or the installation names no Jason, or the read fails whole, Go and Refresh still stand', async ($, on) => {
  const setting: Setting = {}
  const env = { USER: 'robin', get PATH(): string { if (failing) throw new Error('the environment cannot be read'); return '/usr/local/bin:/usr/bin' } }
  let failing = false
  const files: Record<string, string> = {}
  setUp(on, { current: signedIn }, Object.assign(setting, { env, files }))
  await startCard($, on)
  for (const [at, how] of ['missing', 'unset', 'failed'].entries()) {
    if (how === 'unset') setting.installation = null
    if (how === 'failed') { delete setting.installation; failing = true }
    expect(await call($, `toolu_${at}`), how).toContain('Go, Refresh are under this call too')
    const ui = await $.ui.mount(row('desktop', `toolu_${at}`))
    expect((await keys(ui)).slice(0, 2), how).toEqual(['card:go-create', 'card:refresh-start'])
    if (how === 'failed') expect(await texts(ui)).toContain(NOT_READ)
    await ui.unmount()
  }
})

test('a sign-in pressed holds Go for a second after it ends, and the accounts\' own second is as it was', async ($, on) => {
  const replies = { current: signedIn }
  const { prompts, clock } = setUp(on, replies)
  await startCard($, on)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: 'connect:check' })
  const told = prompts.length
  await ui.press({ key: 'card:go-create' })
  await clock.advance(actWaitMs - 1)
  await ui.press({ key: 'card:go-create' })
  expect(prompts).toHaveLength(told)
  await clock.advance(1)
  await goPressed(ui, clock)
  expect(prompts.slice(told)).toEqual(['Go: create this agent as proposed.'])
  await ui.unmount()
})

test('with no Start card drawn last the strip draws the accounts alone', async ($, on) => {
  setUp(on, { current: signedIn })
  expect(await call($)).not.toContain('under this call too')
  const ui = await $.ui.mount(row('desktop'))
  expect((await keys(ui)).filter(each => each?.startsWith('card:'))).toEqual([])
  await ui.unmount()
})

test('under a Start card a slow Reply CLI holds Go back five seconds at most: the accounts are said not read, with Check again', async ($, on) => {
  let release = (): void => {}
  let reached = (): void => {}
  const asked = new Promise<void>(resolve => { reached = resolve })
  const hold = { args: '--profile default auth status --json', until: new Promise<void>(resolve => { release = resolve }), reached: () => reached() }
  const setting: Setting = { hold }
  const { clock, prompts, runs } = setUp(on, { current: signedIn }, setting)
  await startCard($, on)
  let said: string | null = null
  const calling = call($).then(answer => { said = answer })
  await asked
  await clock.advance(4_999)
  expect(said).toBeNull()
  await clock.advance(1)
  await calling
  // No culprit is named: what hung may be the Reply CLI or Jason's own read of its routes.
  const LATE = 'The accounts were not read within five seconds.'
  expect(said).toContain(LATE)
  expect(said).toContain('Go, Refresh are under this call too')
  const ui = await $.ui.mount(row('desktop'))
  expect(await keys(ui)).toEqual(['card:go-create', 'card:refresh-start', 'connect:check'])
  expect(await texts(ui)).toContain(LATE)
  expect(await texts(ui)).toContain('Check again reads them.')
  // The late answer writes nothing over the row and starts no further run; Check again reads the accounts whole, with no
  // such bound.
  delete setting.hold
  const made = runs.length
  const drawn = await texts(ui)
  release()
  await clock.advance(60_000)
  expect(runs).toHaveLength(made)
  expect(await texts(ui)).toEqual(drawn)
  await ui.press({ key: 'connect:check' })
  expect((await keys(ui)).slice(0, 3)).toEqual(['card:go-create', 'card:refresh-start', 'connect:add-gmail'])
  expect(prompts).toHaveLength(1)
  await ui.unmount()
})

test('on another computer the late read is said with no Check again, which is not drawn there', async ($, on) => {
  const slow = heldRun('--profile default auth status --json')
  const { clock } = setUp(on, { current: signedIn }, { hold: slow.hold, info: { isHosted: true } })
  await startCard($, on)
  const calling = call($)
  await slow.asked
  await clock.advance(5_000)
  const said = await calling
  expect(said).toContain('The accounts were not read within five seconds. No account buttons are drawn:')
  expect(said).not.toContain('Check again')
  const ui = await $.ui.mount(row('desktop'))
  expect(await keys(ui)).toEqual(['card:go-create', 'card:refresh-start'])
  expect(await texts(ui)).toContain('The accounts were not read within five seconds.')
  expect((await texts(ui)).join(' ')).not.toContain('Check again')
  slow.release()
  await ui.unmount()
})

for (const [where, plan, surfaces] of [
  ['the Start card offers no Go', {}, ['desktop']],
  ['the session is not open in the desktop app', { who: 'Founders' }, ['terminal']],
] as const) {
  test(`where no Go is drawn (${where}) the read of the accounts is given its own longer limits`, async ($, on) => {
    const slow = heldRun('--profile default auth status --json')
    const { clock } = setUp(on, { current: signedIn }, { hold: slow.hold, surfaces })
    await startCard($, on, plan)
    let said: string | null = null
    const calling = call($).then(answer => { said = answer })
    await slow.asked
    await clock.advance(20_000)
    expect(said).toBeNull()
    slow.release()
    await calling
    expect(said).toContain('Reply account “default”: signed in.')
  })
}

test('with no Start card drawn last the read of the accounts has no such bound: nothing waits for it', async ($, on) => {
  let release = (): void => {}
  let reached = (): void => {}
  const asked = new Promise<void>(resolve => { reached = resolve })
  const { clock } = setUp(on, { current: signedIn }, { hold: { args: '--profile default auth status --json', until: new Promise<void>(resolve => { release = resolve }), reached: () => reached() } })
  let said: string | null = null
  const calling = call($).then(answer => { said = answer })
  await asked
  await clock.advance(20_000)
  expect(said).toBeNull()
  release()
  await calling
  expect(said).toContain('are under this call in Claude Code\'s desktop app.')
})

const FOUR = ['account list --channel email --json', 'account list --channel linkedin --json', 'account pending --channel email --json', 'account pending --channel linkedin --json']
  .map(args => `--profile default ${args}`)
/** A run of the Reply CLI held until the test lets it go, and the moment it was made. */
function heldRun(args: string) {
  let release = (): void => {}
  let reached = (): void => {}
  const asked = new Promise<void>(resolve => { reached = resolve })
  return { asked, release: () => release(), hold: { args, until: new Promise<void>(resolve => { release = resolve }), reached: () => reached() } }
}

test('at the call, once the sign-in is read, both channels\' accounts and links are asked for side by side, before the first answers', async ($, on) => {
  const first = heldRun(FOUR[0]!)
  const { replyArgs } = setUp(on, { current: signedIn }, { hold: first.hold })
  const calling = call($)
  await first.asked
  await new Promise(resolve => setTimeout(resolve, 0))
  // The runs before them need each other's answers, so they are made one after another.
  expect(replyArgs()).toEqual(['--version', '--profile default auth status --json', ...FOUR])
  first.release()
  expect(await calling).toContain('connection')
})

test('what the four come to does not hang on which ends first: the order of the rows and what could not be read are as asked', async ($, on) => {
  const slow = heldRun(FOUR[2]!)
  const replies = { current: { ...signedIn, 'account pending --channel linkedin --json': { exitCode: 1, stderr: json({ error: { code: 'store.read' } }) } } }
  setUp(on, replies, { hold: slow.hold })
  const calling = call($)
  await slow.asked
  await new Promise(resolve => setTimeout(resolve, 0))
  slow.release()
  await calling
  const ui = await $.ui.mount(row('desktop'))
  const late = await texts(ui)
  await ui.unmount()
  expect(late).toContain('LinkedIn links still waiting could not be read. Check again.')
  expect(late).not.toContain('Email links still waiting could not be read. Check again.')
})

test('Check again makes one run at a time, as every act does', async ($, on) => {
  const setting: Setting = {}
  const { replyArgs } = setUp(on, { current: signedIn }, setting)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  const made = replyArgs().length
  const first = heldRun(FOUR[0]!)
  setting.hold = first.hold
  const pressed = ui.press({ key: 'connect:check' })
  await first.asked
  await new Promise(resolve => setTimeout(resolve, 0))
  expect(replyArgs().slice(made)).toEqual(['--version', '--profile default auth status --json', FOUR[0]!])
  first.release()
  await pressed
  expect(replyArgs().slice(made)).toEqual(['--version', '--profile default auth status --json', ...FOUR])
  await ui.unmount()
})

test('for a second after Go or Refresh is pressed no account button acts, Add LinkedIn and its name field among them', async ($, on) => {
  const { replyArgs, clock } = setUp(on, { current: signedIn })
  await startCard($, on)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  const refreshed = async (then: () => Promise<unknown>): Promise<void> => {
    const pressed = ui.press({ key: 'card:refresh-start' })
    await new Promise(resolve => setTimeout(resolve, 0))
    await then()
    await clock.advance(actWaitMs - 1)
    await then()
    await clock.advance(revealWaitMs)
    await pressed
  }
  const made = replyArgs().length
  await refreshed(() => ui.press({ key: 'connect:check' }))
  await refreshed(() => ui.press({ key: 'connect:add-gmail' }))
  await refreshed(() => ui.press({ key: 'connect:add-linkedin' }))
  expect(await ui.find({ type: 'Input', key: 'connect:linkedin-name' })).toBeUndefined()
  // Past the second the field opens, and it is held the same way.
  await ui.press({ key: 'connect:add-linkedin' })
  await refreshed(() => ui.input({ key: 'connect:linkedin-name', text: 'Robin' }))
  expect(replyArgs()).toHaveLength(made)
  await ui.press({ key: 'connect:check' })
  expect(replyArgs().length).toBeGreaterThan(made)
  await ui.unmount()
})

test('Go stays live while an account act runs, past the act\'s first second', async ($, on) => {
  const signing = heldRun('--profile default auth login')
  const { prompts, clock } = setUp(on, { current: { ...signedOut, 'auth login': { exitCode: 0 } } }, { hold: signing.hold })
  await startCard($, on)
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  const signIn = ui.press({ key: 'connect:sign-in' })
  await signing.asked
  await clock.advance(actWaitMs)
  await goPressed(ui, clock)
  expect(prompts).toEqual(['Go: create this agent as proposed.'])
  signing.release()
  await signIn
  await ui.unmount()
})

test('the answer says the buttons stand, and that the call is the turn\'s last, only where that is so', async ($, on) => {
  const setting: Setting = {}
  const replies: { current: Replies } = { current: signedIn }
  setUp(on, replies, setting)
  const LAST = 'The buttons stand under the card now: let this be the turn\'s last tool call'
  expect(await call($, 'toolu_1')).toContain(LAST)
  // No button at all: another computer with no Start card drawn.
  setting.info = { isHosted: true }
  const elsewhere = await call($, 'toolu_2')
  expect(elsewhere).not.toContain('buttons stand')
  expect(elsewhere.endsWith('End with a short line of text to the person; the card shows the rest.')).toBe(true)
  // A Reply CLI to install or update first, and the call to make again: never said to be the last.
  delete setting.info
  replies.current = { ...signedIn, '--version': { exitCode: 0, stdout: '0.1.0' } }
  const old = await call($, 'toolu_3')
  expect(old).toContain('then call this tool again. Do that now, or end with a short line of text to the person that says so.')
  expect(old).not.toContain('last tool call')
})

test('on another computer Go stands with no account button, and the answer says that buttons stand', async ($, on) => {
  setUp(on, { current: signedIn }, { info: { isHosted: true } })
  await startCard($, on)
  const said = await call($)
  expect(said).toContain('No account buttons are drawn')
  expect(said).toContain('Go, Refresh are under this call too')
  expect(said).toContain('The buttons stand under the card now')
})

// Under a Start card of an agent the strip is about the Reply account that agent's sends go through, as Jason's own
// `route resolve` answers it: never a name the model wrote or a card's text holds.

const AGENT = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAV'
const resolves = ['email', 'linkedin'].map(channel => ['/opt/jason/jason', 'route', 'resolve', '--campaign', AGENT, '--operation', 'message.send', '--channel', channel])
/** Two accounts the Reply CLI holds: `dev`, the agent's, and `default`, another. */
const dev = (setting: Setting = {}): Setting => ({
  account: 'dev', current: 'default', profiles: { default: signedInAs('default', 'other@example.test'), li: signedInAs('li', 'li@example.test') },
  routes: routes(null), sends: { email: through({ profile: 'dev' }), linkedin: through({ profile: 'dev' }) }, ...setting,
})

test('under a Start card every read and every act is of the account the agent sends through, and the line names it', async ($, on) => {
  const replies = { current: signedInAs('dev', 'ada@example.test') }
  const { replyArgs, jasonRuns } = setUp(on, replies, dev())
  await startCard($, on, { campaign_id: AGENT })
  expect(await call($)).toContain('Reply account “dev”: signed in.')
  expect(jasonRuns().map(run => run.argv)).toEqual(resolves)
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain('Reply account “dev”: signed in as ada@example.test.')
  await ui.press({ key: 'connect:add-gmail' })
  await ui.unmount()
  const runs = replyArgs().filter(args => args !== '--version')
  expect(runs).toContain('--profile dev account connect --channel email --provider gmail --json')
  for (const args of runs) expect(args).toMatch(/^--profile dev /)
})

test('signed out, Sign in is of that account; Check again asks Jason afresh, so a route changed since is followed', async ($, on) => {
  const setting = dev()
  const { replyArgs, clock } = setUp(on, { current: { ...signedOutAs('dev'), 'auth login': { exitCode: 0 } } }, setting)
  await startCard($, on, { campaign_id: AGENT })
  await call($)
  const ui = await $.ui.mount(row('desktop'))
  await ui.press({ key: 'connect:sign-in' })
  expect(replyArgs()).toContain('--profile dev auth login')
  await clock.advance(actWaitMs)
  setting.sends = { email: through({ profile: 'li' }), linkedin: through({ profile: 'li' }) }
  await ui.press({ key: 'connect:check' })
  expect(await texts(ui)).toContain('Reply account “li”: signed in as li@example.test.')
  await ui.unmount()
})

for (const [named, sends, profile] of [
  ['no route sends the agent\'s messages', {}, 'default'],
  ['another plugin sends them', { email: through({ profile: 'dev' }, 'smtp') }, 'default'],
  ['Reply sends them and the route names no account, so the one the Reply CLI is set to', { email: through(null) }, 'li'],
  ['Reply sends LinkedIn alone', { linkedin: through({ profile: 'dev' }) }, 'dev'],
] as const) {
  test(`which account the strip is about, where ${named}: ${profile}`, async ($, on) => {
    setUp(on, { current: signedInAs('dev', 'ada@example.test') }, dev({ sends, current: 'li' }))
    await startCard($, on, { campaign_id: AGENT })
    expect(await call($)).toContain(`Reply account “${profile}”: signed in.`)
  })
}

test('where the agent\'s route could not be read the strip says so, runs nothing of any account and offers Check again alone', async ($, on) => {
  const failed: Answer = { exitCode: 3, stderr: 'Jason is not running. Start it with jason runtime start.' }
  const { replyArgs, jasonRuns } = setUp(on, { current: signedInAs('dev', 'ada@example.test') }, dev({ sends: { email: through({ profile: 'dev' }), linkedin: failed } }))
  await startCard($, on, { campaign_id: AGENT })
  expect(await call($)).toContain('Which Reply account this agent sends through could not be read.')
  expect(replyArgs()).toEqual(['--version'])
  // Jason's default is never read in its place.
  expect(jasonRuns().map(run => run.argv)).toEqual(resolves)
  const ui = await $.ui.mount(row('desktop'))
  expect((await keys(ui)).filter(key => key?.startsWith('connect:'))).toEqual(['connect:check'])
  await ui.unmount()
})

test('where email and LinkedIn go through two accounts the strip is about email\'s, names LinkedIn\'s, and adds no LinkedIn account to the wrong one', async ($, on) => {
  const { replyArgs } = setUp(on, { current: signedInAs('dev', 'ada@example.test') }, dev({ sends: { email: through({ profile: 'dev' }), linkedin: through({ profile: 'li' }) } }))
  await startCard($, on, { campaign_id: AGENT })
  const OTHER = 'This agent’s LinkedIn messages go through Reply account “li”: sign it in and connect it on Jason Desktop’s Accounts page.'
  expect(await call($)).toContain(OTHER)
  const ui = await $.ui.mount(row('desktop'))
  expect(await texts(ui)).toContain(OTHER)
  expect((await keys(ui)).filter(key => key?.startsWith('connect:'))).toEqual(['connect:add-gmail', 'connect:add-outlook', 'connect:check'])
  expect(replyArgs().filter(args => args.includes('--profile li'))).toEqual([])
  await ui.unmount()
})

test('an account\'s name is one argument whatever words it holds, and one of another shape reaches no run', async ($, on) => {
  const odd = 'work --profile default'
  const setting = dev({ account: odd, sends: { email: through({ profile: odd }) } })
  const { runs, replyArgs } = setUp(on, { current: signedInAs(odd, 'ada@example.test') }, setting)
  await startCard($, on, { campaign_id: AGENT })
  await call($, 'toolu_1')
  const named = runs.filter(run => run.argv.includes('--profile'))
  expect(named.length).toBeGreaterThan(0)
  for (const run of named) expect(run.argv.slice(1, 3)).toEqual(['--profile', odd])
  for (const [at, bad] of ['a\nb', '  ', 'x'.repeat(65)].entries()) {
    setting.sends = { email: through({ profile: bad }) }
    const made = replyArgs().length
    await call($, `toolu_bad_${at}`)
    expect(replyArgs().slice(made), JSON.stringify(bad)).toEqual(['--version'])
  }
})

test('a campaign\'s id of another shape, as a model may write one, is asked of nobody: Jason\'s default, as with no agent', async ($, on) => {
  const { jasonRuns } = setUp(on, { current: signedInAs('dev', 'ada@example.test') }, dev())
  await startCard($, on, { campaign_id: `${AGENT} --operation x`, who: 'Founders' })
  expect(await call($)).toContain('Reply account “default”')
  expect(jasonRuns().map(run => run.argv.slice(1).join(' '))).toEqual(['route list'])
})

for (const [how, sends, current] of [
  ['the route names it', { email: through({ profile: '--config' }), linkedin: through({ profile: 'dev' }) }, 'default'],
  ['the route names none and the Reply CLI is set to it', { email: through(null) }, '-dev'],
] as const) {
  test(`an agent's account whose name begins with a dash is handed to no run, as a route that could not be read: ${how}`, async ($, on) => {
    const { runs, jasonRuns } = setUp(on, { current: signedInAs('dev', 'ada@example.test') }, dev({ sends, current }))
    await startCard($, on, { campaign_id: AGENT })
    expect(await call($)).toContain('Which Reply account this agent sends through could not be read.')
    expect(runs.filter(run => run.argv.includes('--profile'))).toEqual([])
    expect(jasonRuns().map(run => run.argv)).toEqual(resolves)
    const ui = await $.ui.mount(row('desktop'))
    expect((await keys(ui)).filter(key => key?.startsWith('connect:'))).toEqual(['connect:check'])
    await ui.press({ key: 'connect:check' })
    expect(runs.filter(run => run.argv.includes('--profile'))).toEqual([])
    await ui.unmount()
  })
}
