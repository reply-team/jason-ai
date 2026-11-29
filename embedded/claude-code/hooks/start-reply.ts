import type { EngineInterface } from 'claude-code'

import type { RunResult } from './start-model'

// Starting the Reply CLI with no shell, and handing a link to the system's opener, as Jason Desktop does
// (desktop/src/program-path.ts, desktop/src/programs.ts). The module has no Node: the PATH, the files and the
// system are read through `$`.

/** What the lookup reads: the system, the PATH, and whether a file is there. */
export type PathLookup = {
  isWindows: boolean
  path: string
  pathext: string | undefined
  isFile: (file: string) => Promise<boolean>
  readText: (file: string) => Promise<string | null>
}

/** program-path.ts:20. */
const defaultPathext = '.COM;.EXE;.BAT;.CMD'

// Windows' path words, the few the lookup needs (node:path's win32 is not here).
const join = (directory: string, name: string): string => `${directory.replace(/[\\/]+$/, '')}\\${name}`
const dirname = (file: string): string => file.slice(0, Math.max(file.lastIndexOf('\\'), file.lastIndexOf('/')))
const basename = (file: string): string => file.slice(Math.max(file.lastIndexOf('\\'), file.lastIndexOf('/')) + 1)
const extname = (file: string): string => {
  const name = basename(file)
  const dot = name.lastIndexOf('.')
  return dot <= 0 ? '' : name.slice(dot)
}

/**
 * program-path.ts:23-38, on Windows: the first file the PATH resolves the name to, each folder tried with each of
 * PATHEXT's extensions in order, or null. No `where`: the PATH itself is read.
 */
export async function findOnPath(name: string, lookup: PathLookup): Promise<string | null> {
  const extensions = (lookup.pathext || defaultPathext).split(';').filter(Boolean).map(extension => extension.toLowerCase())
  for (const raw of lookup.path.split(';')) {
    const directory = raw.trim().replace(/^"(.*)"$/, '$1')
    if (directory === '') continue
    for (const extension of extensions) {
      const candidate = join(directory, name + extension)
      if (await lookup.isFile(candidate)) return candidate
    }
  }
  return null
}

/**
 * program-path.ts:72-80, exactly: the script, relative to the batch file's folder, that a batch file npm wrote hands
 * to Node; null for any other batch file, and for a script outside the folder.
 */
export function npmScript(text: string): string | null {
  const packaged = /"%_prog%"\s+"%dp0%\\([^"%]+)"\s*%\*/i.exec(text)
  const npm = /"%NODE_EXE%"\s+"%NPM_CLI_JS%"\s*%\*/i.test(text) ? /SET\s+"NPM_CLI_JS=%~dp0\\([^"%]+)"/i.exec(text) : null
  const shim = packaged ?? npm
  const relative = shim?.[1]
  if (relative === undefined) return null
  if (relative.split(/[\\/]/).some(part => part === '..') || /^[a-z]:/i.test(relative)) return null
  return relative
}

/** How to start the Reply CLI: a file and the arguments before its own; why not; or that it is not there. */
export type Launch = { file: string; prefix: string[] } | { refused: string } | { missing: true }

/**
 * program-path.ts:49-64 and programs.ts:125-131. On Windows the PATH is read: an executable starts as it is, and npm's
 * batch file is read for the script it hands to Node, which is then started with Node directly (the node.exe beside
 * the batch file, else Node from the PATH); any other batch file is refused, never run. On macOS and Linux `reply`
 * is started by its name.
 */
export async function launchOf(lookup: PathLookup): Promise<Launch> {
  if (!lookup.isWindows) return { file: 'reply', prefix: [] }
  const found = await findOnPath('reply', lookup)
  if (found === null) return { missing: true }
  const extension = extname(found).toLowerCase()
  if (extension !== '.cmd' && extension !== '.bat') return { file: found, prefix: [] }
  const text = await lookup.readText(found)
  const here = dirname(found)
  const script = text === null ? null : npmScript(text)
  if (script === null) {
    return { refused: `${basename(found)} is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.` }
  }
  const besideIt = join(here, 'node.exe')
  const node = (await lookup.isFile(besideIt)) ? besideIt : await findOnPath('node', lookup)
  if (node === null) return { refused: `${basename(found)} needs Node.js, which is not on the PATH.` }
  return { file: node, prefix: [join(here, script)] }
}

type Engine = EngineInterface

/** The lookup over this machine, read through `$`. */
export async function lookupOn($: Engine): Promise<PathLookup> {
  const { sysname } = await $.session.machine()
  return {
    isWindows: sysname === 'Windows_NT',
    path: (await $.env.get('PATH')) ?? '',
    pathext: await $.env.get('PATHEXT'),
    isFile: file => $.fs.stat(file).then(stat => stat.kind === 'file', () => false),
    readText: file => $.fs.read(file).then(text => text, () => null),
  }
}

/** Runs the CLI as the launch says; exit -1 when it could not be started or outlasted its limit. */
export async function runLaunch($: Engine, launch: { file: string; prefix: string[] }, args: readonly string[], timeoutMs: number): Promise<RunResult> {
  try {
    const result = await $.process.run([launch.file, ...launch.prefix, ...args], { timeoutMs })
    return { exit: result.exitCode, stdout: result.stdout, stderr: result.stderr }
  } catch {
    return { exit: -1, stdout: '', stderr: '' }
  }
}

/**
 * The argv that hands a link to the system's browser, never through a shell. Windows: rundll32's
 * `url.dll,FileProtocolHandler`, from the system folder by its full path, which takes the rest of its command line as
 * the address and exits with a code, where explorer.exe reads a comma as its own separator and always exits 1.
 * macOS: `open`. Linux: `xdg-open`.
 */
export async function openerArgv($: Engine, link: string): Promise<string[]> {
  const { sysname } = await $.session.machine()
  if (sysname === 'Windows_NT') {
    const root = (await $.env.get('SystemRoot')) ?? 'C:\\Windows'
    return [join(join(root, 'System32'), 'rundll32.exe'), 'url.dll,FileProtocolHandler', link]
  }
  if (sysname === 'Darwin') return ['/usr/bin/open', link]
  return ['xdg-open', link]
}

/** Hands the link to the opener; whether the opener said it took it. The link is kept nowhere and logged nowhere. */
export async function openLink($: Engine, link: string): Promise<boolean> {
  try {
    const result = await $.process.run(await openerArgv($, link), { timeoutMs: 15_000 })
    return result.exitCode === 0
  } catch {
    return false
  }
}
