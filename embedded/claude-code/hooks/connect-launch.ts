// How the connect strip finds and starts the provider's program, and how it hands a link to the system's opener, never
// through a shell. The program is found as Jason Desktop finds it (desktop/src/program-path.ts, programs.ts): the PATH
// is walked in the module on every system, with PATHEXT on Windows. Two rules are this module's own and stricter than
// Desktop's: an entry of the PATH that is not an absolute path is skipped, since a Claude Code session stands in a
// project folder whose files must never become the program; and no batch file is ever started, a Node that is one
// included. Desktop opens a link with Electron's `shell.openExternal`; this module has no such road, so it hands the
// link to the system's opener by argv.
//
// Plain: no engine. What it reads of the machine (the PATH, whether a file is there, a file's text) is handed in.

import type { Platform } from './decide-core'

/** What the lookup reads: the system, the PATH, and whether a file is there. */
export type PathLookup = {
  readonly isWindows: boolean
  readonly path: string
  readonly pathext: string | undefined
  readonly isFile: (file: string) => Promise<boolean>
  readonly readText: (file: string) => Promise<string | null>
}

/** How to start the program: a file and the arguments before its own; why not; or that it is not there. */
export type Launch =
  | { readonly kind: 'found'; readonly file: string; readonly prefix: readonly string[] }
  | { readonly kind: 'refused'; readonly sentence: string }
  | { readonly kind: 'missing' }

/** program-path.ts:20. */
const defaultPathext = '.COM;.EXE;.BAT;.CMD'

// Windows' path words, the few the lookup needs.
const join = (directory: string, name: string): string => `${directory.replace(/[\\/]+$/, '')}\\${name}`
const joinPosix = (directory: string, name: string): string => `${directory.replace(/\/+$/, '')}/${name}`
const dirname = (file: string): string => file.slice(0, Math.max(file.lastIndexOf('\\'), file.lastIndexOf('/')))
const basename = (file: string): string => file.slice(Math.max(file.lastIndexOf('\\'), file.lastIndexOf('/')) + 1)
const extname = (file: string): string => {
  const name = basename(file)
  const dot = name.lastIndexOf('.')
  return dot <= 0 ? '' : name.slice(dot).toLowerCase()
}

// An absolute folder by the rule installation.ts holds a path to: a drive letter and a separator on Windows (a network
// share is refused: no program is started from one), a single POSIX root elsewhere.
const windowsFolder = /^[A-Za-z]:[\\/]/
const posixFolder = /^\/(?!\/)/

/** The files Windows starts as programs of their own: an executable image. Anything else is never started. */
const executableImages: readonly string[] = ['.exe', '.com']

/**
 * program-path.ts:23-38, with one rule of its own: the first file the PATH resolves the name to, or null. On Windows
 * each folder is tried with each of PATHEXT's extensions in order; elsewhere the name alone. An entry that is not an
 * absolute folder (`.`, `node_modules\.bin`, an empty one) is skipped, never resolved against the session's folder.
 */
export async function findOnPath(name: string, lookup: PathLookup): Promise<string | null> {
  if (!lookup.isWindows) {
    for (const directory of lookup.path.split(':')) {
      if (!posixFolder.test(directory)) continue
      const candidate = joinPosix(directory, name)
      if (await lookup.isFile(candidate)) return candidate
    }
    return null
  }
  const extensions = (lookup.pathext || defaultPathext).split(';').filter(Boolean).map(extension => extension.toLowerCase())
  for (const raw of lookup.path.split(';')) {
    const directory = raw.trim().replace(/^"(.*)"$/, '$1')
    if (!windowsFolder.test(directory)) continue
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

/** Every line npm writes above the call where the package's command needs no interpreter; blank lines are not counted. */
const imageShimHead: readonly string[] = ['@ECHO off', 'GOTO start', ':find_dp0', 'SET dp0=%~dp0', 'EXIT /b', ':start', 'SETLOCAL', 'CALL :find_dp0']

/**
 * program-path.ts `npmImage`, exactly: the executable, relative to the batch file's folder, that a batch file npm wrote
 * starts with no interpreter; null for any other batch file, and for a target that is no `.exe` or `.com` under
 * `node_modules`.
 */
export function npmImage(text: string): string | null {
  const lines = text.split('\n').map(line => line.trimEnd()).filter(line => line !== '')
  if (lines.length !== imageShimHead.length + 1 || imageShimHead.some((line, at) => lines[at] !== line)) return null
  const relative = /^"%dp0%\\(node_modules\\[^"%!]+\.(?:exe|com))" +%\*$/i.exec(lines[imageShimHead.length] ?? '')?.[1]
  if (relative === undefined || relative.split(/[\\/]/).some(part => part === '..' || part.includes(':'))) return null
  return relative
}

/**
 * program-path.ts:49-64 and programs.ts:125-131, with one rule of its own. The PATH is walked for the name. On Windows
 * an executable image starts as it is, and npm's batch file is read for what it starts: an executable the package ships,
 * started directly where it is there, or the script it hands to Node, which is then started with Node directly: the node.exe beside the batch file, else the first `node` on the PATH, and only where
 * that is an executable image too. Any other batch file, and any other kind of file, is refused, never run.
 */
export async function launchOf(name: string, lookup: PathLookup): Promise<Launch> {
  const found = await findOnPath(name, lookup)
  if (found === null) return { kind: 'missing' }
  if (!lookup.isWindows) return { kind: 'found', file: found, prefix: [] }
  const extension = extname(found)
  if (executableImages.includes(extension)) return { kind: 'found', file: found, prefix: [] }
  if (extension !== '.cmd' && extension !== '.bat') {
    return { kind: 'refused', sentence: `${basename(found)} is not a program Jason starts: only an executable or npm's batch file is.` }
  }
  const text = await lookup.readText(found)
  const here = dirname(found)
  const image = text === null ? null : npmImage(text)
  if (image !== null) {
    const file = join(here, image)
    if (await lookup.isFile(file)) return { kind: 'found', file, prefix: [] }
    return { kind: 'refused', sentence: `${basename(found)} starts ${file}, which is not there: install the program again.` }
  }
  const script = text === null ? null : npmScript(text)
  if (script === null) {
    return { kind: 'refused', sentence: `${basename(found)} is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.` }
  }
  const besideIt = join(here, 'node.exe')
  const node = (await lookup.isFile(besideIt)) ? besideIt : await findOnPath('node', lookup)
  if (node === null) return { kind: 'refused', sentence: `${basename(found)} needs Node.js, which is not on the PATH.` }
  if (!executableImages.includes(extname(node))) {
    return { kind: 'refused', sentence: `${basename(found)} needs Node.js, and the first node on the PATH, ${basename(node)}, is a batch file, which Jason never starts.` }
  }
  return { kind: 'found', file: node, prefix: [join(here, script)] }
}

const windowsRoot = /^[A-Za-z]:\\[^\u0000-\u001f"]*$/

/**
 * The argv that hands a link to the system's browser, never through a shell, or null where this system has no opener
 * the module can name. Windows: rundll32's `url.dll,FileProtocolHandler`, both from the system folder by their full
 * paths, which takes the rest of its command line as the address and exits with a code, where explorer.exe reads a
 * comma as its own separator and always exits 1. A system root that is not a plain drive path is not taken from the
 * environment. macOS: `/usr/bin/open`. Linux: the `xdg-open` the PATH finds, handed in (null where none is found).
 */
export function openerArgv(platform: Platform | undefined, systemRoot: string | undefined, link: string, xdgOpen: string | null = null): readonly string[] | null {
  if (platform === 'windows') {
    const root = systemRoot !== undefined && windowsRoot.test(systemRoot) ? systemRoot : 'C:\\Windows'
    const system = join(root, 'System32')
    return [join(system, 'rundll32.exe'), `${join(system, 'url.dll')},FileProtocolHandler`, link]
  }
  if (platform === 'macos') return ['/usr/bin/open', link]
  if (platform === 'linux' && xdgOpen !== null) return [xdgOpen, link]
  return null
}
