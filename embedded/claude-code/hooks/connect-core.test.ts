import { expect, test } from 'claude-code/testing'

import { actsOf, answerSentence, checkedSentence, isOpenableLink, perform, readFacts } from './connect-core'
import type { Facts, Tools } from './connect-core'
import { npmScript, openerArgv } from './connect-launch'

// The core alone: no engine, every program a function the test holds.

const facts = (over: Partial<Facts> = {}): Facts => ({
  program: 'current', refused: null, version: '0.24.1', signedIn: true, user: 'robin@example.test', absent: [], unread: [], pending: [], ...over,
})

test('Desktop\'s link check: https to a host name, nothing else', () => {
  expect(isOpenableLink('https://connect.example.test/l/1')).toBe(true)
  for (const bad of ['http://a.test/', 'https://a.test:1/', 'https://u@a.test/', 'https://10.0.0.1/', 'https://localhost/', 'https://[::1]/', 'https://a.test/ x', 7, null]) {
    expect(isOpenableLink(bad)).toBe(false)
  }
})

test('the buttons follow the program\'s state: none for a program that is missing, refused or too old', () => {
  expect(actsOf(facts({ program: 'missing' }))).toEqual([])
  expect(actsOf(facts({ program: 'refused' }))).toEqual([])
  expect(actsOf(facts({ program: 'below' }))).toEqual([])
  expect(actsOf(facts({ signedIn: false }))).toEqual(['sign-in', 'check'])
  expect(actsOf(facts())).toEqual(['add-gmail', 'add-outlook', 'add-linkedin', 'check'])
  expect(actsOf(facts({ absent: ['email'] }))).toEqual(['add-linkedin', 'check'])
})

test('the model\'s sentences carry no account\'s address and no link', () => {
  const pending = [{ channel: 'email', name: 'New Gmail', kind: 'connect', expiresAt: null, expired: false }] as const
  const said = answerSentence(facts({ pending }), { unset: null, desktop: true })
  expect(said).toContain('1 connection made and not finished yet.')
  expect(said).not.toContain('New Gmail')
  expect(checkedSentence(facts({ pending }))).toBe('Checked Reply again: signed in, and 1 connection is waiting to be finished.')
  expect(checkedSentence(facts({ signedIn: false }))).toBe('Checked Reply again: not signed in.')
})

test('the opener is taken from a system root of a plain drive path only', () => {
  expect(openerArgv('windows', 'D:\\Win', 'https://a.test/')).toEqual(['D:\\Win\\System32\\rundll32.exe', 'url.dll,FileProtocolHandler', 'https://a.test/'])
  expect(openerArgv('windows', '\\\\share\\x', 'https://a.test/')[0]).toBe('C:\\Windows\\System32\\rundll32.exe')
  expect(openerArgv('windows', undefined, 'https://a.test/')[0]).toBe('C:\\Windows\\System32\\rundll32.exe')
  expect(openerArgv('linux', undefined, 'https://a.test/')).toEqual(['xdg-open', 'https://a.test/'])
})

test('a script outside the batch file\'s folder is no script npm wrote', () => {
  expect(npmScript('"%_prog%"  "%dp0%\\..\\evil.js" %*')).toBeNull()
  expect(npmScript('"%_prog%"  "%dp0%\\C:\\evil.js" %*')).toBeNull()
  expect(npmScript('"%NODE_EXE%" "%NPM_CLI_JS%" %*\r\nSET "NPM_CLI_JS=%~dp0\\node_modules\\npm\\bin\\npm-cli.js"')).toBe('node_modules\\npm\\bin\\npm-cli.js')
})

test('an opener that throws is a link not opened: the list is read again and nothing is told', async () => {
  const runs: string[] = []
  const tools: Tools = {
    find: async () => ({ kind: 'found', file: 'reply', prefix: [] }),
    run: async argv => {
      runs.push(argv.slice(1).join(' '))
      const args = argv.slice(1).join(' ')
      if (args === '--version') return { exitCode: 0, stdout: '0.24.1', stderr: '' }
      if (args === 'auth status --json') return { exitCode: 0, stdout: '{"authenticated":true}', stderr: '' }
      if (args.startsWith('account connect')) return { exitCode: 0, stdout: '{"channel":"email","link":"https://a.test/l","kind":"connect","link_kind":"connection_link"}', stderr: '' }
      return { exitCode: 0, stdout: '{"items":[]}', stderr: '' }
    },
    open: async () => { throw new Error('no opener') },
  }
  const done = await perform(tools, { act: 'add-gmail' })
  expect(done.line).toBe('The browser could not be asked to open the link; the list is read again.')
  expect(done.tell).toBeNull()
  expect(done.facts).toEqual(await readFacts(tools))
})
