import { expect, test } from 'claude-code/testing'

import { installationOf, NO_DATA_DIR, NOT_SET_UP, runnerFor } from './installation'

const WINDOWS = '{"executable":"C:\\\\Jason\\\\jason.exe","data_dir":"D:\\\\scratch\\\\data"}'
const POSIX = '{"executable":"/opt/jason/jason","data_dir":"/home/ada/.jason","written_by":"0.52.0"}'

test('the file names the program and the data directory', () => {
  expect(installationOf(WINDOWS, 'windows')).toEqual({ ok: true, executable: 'C:\\Jason\\jason.exe', dataDir: 'D:\\scratch\\data' })
  expect(installationOf(POSIX, 'linux')).toEqual({ ok: true, executable: '/opt/jason/jason', dataDir: '/home/ada/.jason' })
})

test('a path is absolute by the rule of the system the session runs on', () => {
  // On Windows a path from a POSIX root hangs off whatever drive is current; elsewhere a drive letter is a plain name.
  expect(installationOf(POSIX, 'windows')).toEqual({ ok: false, sentence: NOT_SET_UP })
  expect(installationOf('{"executable":"C:\\\\Jason\\\\jason.exe","data_dir":"/data"}', 'windows')).toEqual({ ok: false, sentence: NOT_SET_UP })
  for (const platform of ['macos', 'linux', 'wsl', 'unknown', undefined] as const) {
    expect(installationOf(POSIX, platform).ok).toBe(true)
    expect(installationOf(WINDOWS, platform)).toEqual({ ok: false, sentence: NOT_SET_UP })
  }
})

test('a file that names no data directory is no installation, and the strip says why', () => {
  // Without one the child would take whatever JASON_DATA_DIR the session carries, and decide in that Jason.
  for (const text of ['{"executable":"/usr/local/bin/jason"}', '{"executable":"/opt/jason/jason","data_dir":null}']) {
    const read = installationOf(text, 'linux')
    expect(read.ok).toBe(false)
    expect(!read.ok && read.sentence).toBe(NO_DATA_DIR)
  }
  expect(NO_DATA_DIR).not.toBe(NOT_SET_UP)
})

test('a file that is absent, unreadable or not this shape leaves the strip with no buttons', () => {
  for (const [text, platform] of [
    [null, 'linux'], ['', 'linux'], ['not json', 'linux'], ['[]', 'linux'], ['{}', 'linux'], ['{"executable":""}', 'linux'],
    ['{"executable":7}', 'linux'], ['{"executable":"jason"}', 'linux'], ['{"executable":"bin/jason","data_dir":"/d"}', 'linux'],
    ['{"executable":"/opt/jason","data_dir":"data"}', 'linux'], ['{"executable":"/opt/jason","data_dir":7}', 'linux'],
    ['{"executable":"/opt/ja\\nson","data_dir":"/d"}', 'linux'], ['{"executable":"/opt/jason","data_dir":""}', 'linux'],
    ['{"executable":"//server/share/jason","data_dir":"/d"}', 'linux'],
    ['{"executable":".\\\\jason.exe","data_dir":"D:\\\\d"}', 'windows'],
    ['{"executable":"\\\\\\\\server\\\\share\\\\jason.exe","data_dir":"D:\\\\d"}', 'windows'],
    ['{"executable":"C:jason.exe","data_dir":"D:\\\\d"}', 'windows'],
  ] as const) {
    const read = installationOf(text, platform)
    expect(read.ok).toBe(false)
    expect(!read.ok && read.sentence).toBe(NOT_SET_UP)
  }
})

test('the runner starts the installation program by argv, with its data directory in the environment', async () => {
  const calls: { argv: readonly string[]; env: Record<string, string> | undefined }[] = []
  const run = runnerFor({ ok: true, executable: 'C:\\Jason\\jason.exe', dataDir: 'D:\\data' }, async (argv, init) => {
    calls.push({ argv, env: init.env })
    return { exitCode: 0, stdout: '{}', stderr: '' }
  })
  await run(['jason', 'approval', 'get', 'apr_1'])
  expect(calls).toEqual([{ argv: ['C:\\Jason\\jason.exe', 'approval', 'get', 'apr_1'], env: { JASON_DATA_DIR: 'D:\\data' } }])
  await expect(run(['reply', 'auth', 'status'])).rejects.toThrow()
  expect(calls).toHaveLength(1)
})
