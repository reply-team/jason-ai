import { expect, test } from 'claude-code/testing'

import { installationOf, NO_DATA_DIR, NOT_SET_UP, runnerFor } from './installation'

test('the file names the program and the data directory', () => {
  expect(installationOf('{"executable":"C:\\\\Jason\\\\jason.exe","data_dir":"D:\\\\scratch\\\\data"}'))
    .toEqual({ ok: true, executable: 'C:\\Jason\\jason.exe', dataDir: 'D:\\scratch\\data' })
  expect(installationOf('{"executable":"/opt/jason/jason","data_dir":"/home/ada/.jason","written_by":"0.52.0"}'))
    .toEqual({ ok: true, executable: '/opt/jason/jason', dataDir: '/home/ada/.jason' })
})

test('a file that names no data directory is no installation, and the strip says why', () => {
  // Without one the child would take whatever JASON_DATA_DIR the session carries, and decide in that Jason.
  for (const text of ['{"executable":"/usr/local/bin/jason"}', '{"executable":"/opt/jason/jason","data_dir":null}']) {
    const read = installationOf(text)
    expect(read.ok).toBe(false)
    expect(!read.ok && read.sentence).toBe(NO_DATA_DIR)
  }
  expect(NO_DATA_DIR).not.toBe(NOT_SET_UP)
})

test('a file that is absent, unreadable or not this shape leaves the strip with no buttons', () => {
  for (const text of [
    null, '', 'not json', '[]', '{}', '{"executable":""}', '{"executable":7}', '{"executable":"jason"}',
    '{"executable":".\\\\jason.exe","data_dir":"/d"}', '{"executable":"bin/jason","data_dir":"/d"}',
    '{"executable":"\\\\\\\\server\\\\share\\\\jason.exe","data_dir":"/d"}', '{"executable":"C:jason.exe","data_dir":"/d"}',
    '{"executable":"/opt/jason","data_dir":"data"}', '{"executable":"/opt/jason","data_dir":7}',
    '{"executable":"/opt/ja\\nson","data_dir":"/d"}', '{"executable":"/opt/jason","data_dir":""}',
  ]) {
    const read = installationOf(text)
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
