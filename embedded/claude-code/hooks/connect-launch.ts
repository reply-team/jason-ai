// How the connect strip finds and starts the provider's program, and how it hands a link to the system's opener: as
// Jason Desktop does (desktop/src/program-path.ts, desktop/src/programs.ts), never through a shell.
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

/**
 * program-path.ts:49-64 and programs.ts:125-131. On Windows the PATH is read: an executable starts as it is, and npm's
 * batch file is read for the script it hands to Node, which is then started with Node directly (the node.exe beside
 * the batch file, else Node from the PATH); any other batch file is refused, never run. Elsewhere the program is
 * started by its name.
 */
export async function launchOf(name: string, lookup: PathLookup): Promise<Launch> {
  if (!lookup.isWindows) return { kind: 'found', file: name, prefix: [] }
  const found = await findOnPath(name, lookup)
  if (found === null) return { kind: 'missing' }
  const extension = extname(found).toLowerCase()
  if (extension !== '.cmd' && extension !== '.bat') return { kind: 'found', file: found, prefix: [] }
  const text = await lookup.readText(found)
  const here = dirname(found)
  const script = text === null ? null : npmScript(text)
  if (script === null) {
    return { kind: 'refused', sentence: `${basename(found)} is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.` }
  }
  const besideIt = join(here, 'node.exe')
  const node = (await lookup.isFile(besideIt)) ? besideIt : await findOnPath('node', lookup)
  if (node === null) return { kind: 'refused', sentence: `${basename(found)} needs Node.js, which is not on the PATH.` }
  return { kind: 'found', file: node, prefix: [join(here, script)] }
}

const windowsRoot = /^[A-Za-z]:\\[^\u0000-\u001f"]*$/

/**
 * The argv that hands a link to the system's browser, never through a shell. Windows: rundll32's
 * `url.dll,FileProtocolHandler`, from the system folder by its full path, which takes the rest of its command line as
 * the address and exits with a code, where explorer.exe reads a comma as its own separator and always exits 1. A
 * system root that is not a plain drive path is not taken from the environment. macOS: `open`. Elsewhere: `xdg-open`.
 */
export function openerArgv(platform: Platform | undefined, systemRoot: string | undefined, link: string): readonly string[] {
  if (platform === 'windows') {
    const root = systemRoot !== undefined && windowsRoot.test(systemRoot) ? systemRoot : 'C:\\Windows'
    return [join(join(root, 'System32'), 'rundll32.exe'), 'url.dll,FileProtocolHandler', link]
  }
  if (platform === 'macos') return ['/usr/bin/open', link]
  return ['xdg-open', link]
}
