import { expect, test } from 'claude-code/testing'

import { installationOf, NOT_SET_UP, runnerFor } from './installation'

test('the file names the program and, when it is not the default, the data directory', () => {
  expect(installationOf('{"executable":"C:\\\\Jason\\\\jason.exe","data_dir":"D:\\\\scratch\\\\data"}'))
    .toEqual({ ok: true, executable: 'C:\\Jason\\jason.exe', dataDir: 'D:\\scratch\\data' })
  expect(installationOf('{"executable":"/usr/local/bin/jason"}')).toEqual({ ok: true, executable: '/usr/local/bin/jason', dataDir: null })
  expect(installationOf('{"executable":"/opt/jason/jason","data_dir":null,"written_by":"0.52.0"}'))
    .toEqual({ ok: true, executable: '/opt/jason/jason', dataDir: null })
})

test('a file that is absent, unreadable or not this shape leaves the strip with no buttons', () => {
  for (const text of [
    null, '', 'not json', '[]', '{}', '{"executable":""}', '{"executable":7}', '{"executable":"jason"}',
    '{"executable":".\\\\jason.exe"}', '{"executable":"bin/jason"}', '{"executable":"\\\\\\\\server\\\\share\\\\jason.exe"}',
    '{"executable":"C:jason.exe"}', '{"executable":"/opt/jason","data_dir":"data"}', '{"executable":"/opt/jason","data_dir":7}',
    '{"executable":"/opt/ja\\nson"}', '{"executable":"/opt/jason","data_dir":""}',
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
  const plain = runnerFor({ ok: true, executable: '/opt/jason', dataDir: null }, async (argv, init) => {
    calls.push({ argv, env: init.env })
    return { exitCode: 0, stdout: '{}', stderr: '' }
  })
  await plain(['jason', 'decision', 'get', 'dec_1'])
  expect(calls.at(-1)).toEqual({ argv: ['/opt/jason', 'decision', 'get', 'dec_1'], env: undefined })
  await expect(plain(['reply', 'auth', 'status'])).rejects.toThrow()
})
