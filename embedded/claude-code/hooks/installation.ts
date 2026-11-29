// Which Jason the strip runs: the program and the data directory of the installation that placed the plugin, as
// that installation wrote them into `installation.json` beside `.claude-plugin/`. Never a `jason` found on the PATH,
// never the session's working directory, and never a data directory the session's environment names: the strip of
// one installation reaches no other runtime on the machine.
//
// The file: {"executable": "<absolute path of the program>", "data_dir": "<absolute path>"}. Both are required: the
// installation that places the plugin always writes its data directory, the default one included, since a child
// started without it would take whatever JASON_DATA_DIR the session carries. Other members are ignored, so a later
// installation may add some.

import type { Platform, Run, RunResult } from './decide-core'

/** The file's name, beside the plugin's `.claude-plugin/` folder. */
export const INSTALLATION_FILE = 'installation.json'

/** What the strip says, and draws no button for, when the file is absent or not its shape. */
export const NOT_SET_UP = 'Jason is not set up for this plugin: run jason skills install from the installation it belongs to.'

/** What the strip says, and draws no button for, when the file names no data directory. */
export const NO_DATA_DIR = 'This plugin\'s installation.json names no data directory, so a press could reach another Jason: run jason skills install from the installation it belongs to.'

export type Installation =
  | { readonly ok: true; readonly executable: string; readonly dataDir: string }
  | { readonly ok: false; readonly sentence: string }

// Absolute by the rule of the system the session runs on, as the account is read by it: on Windows a drive letter and
// a separator (a path from a bare root hangs off whatever drive is current), elsewhere a POSIX root (where a drive
// letter is a plain name in the working directory). A network share is refused: a program is never started from one.
const windowsAbsolute = /^[A-Za-z]:[\\/]/
const posixAbsolute = /^\/(?!\/)/
const plain = (value: string): boolean => !/[\u0000-\u001f]/.test(value)
const isAbsolutePath = (value: unknown, platform: Platform | undefined): value is string =>
  typeof value === 'string' && value.length > 0 && plain(value)
  && (platform === 'windows' ? windowsAbsolute : posixAbsolute).test(value)

/**
 * The installation the file names, or why the strip has none: null is a file that could not be read. The platform is
 * the session's, as the host names it.
 */
export function installationOf(text: string | null, platform: Platform | undefined): Installation {
  const refused = { ok: false, sentence: NOT_SET_UP } as const
  if (text === null) return refused
  let parsed: unknown
  try {
    parsed = JSON.parse(text)
  } catch {
    return refused
  }
  if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) return refused
  const { executable, data_dir: dataDir } = parsed as { executable?: unknown; data_dir?: unknown }
  if (!isAbsolutePath(executable, platform)) return refused
  if (dataDir === undefined || dataDir === null) return { ok: false, sentence: NO_DATA_DIR }
  if (!isAbsolutePath(dataDir, platform)) return refused
  return { ok: true, executable, dataDir }
}

/** How long one command may take: past it the child is killed, and a deciding press reads the item again. */
export const commandTimeoutMs = 60_000

/** What the strip hands the engine's process runner: the argv, and the variables set over the session's own. */
export type ProcessRun = (argv: readonly string[], init: { env: Record<string, string>; timeoutMs: number }) => Promise<RunResult>

/**
 * The runner of the core over the installation's program: the core's `jason` becomes the program's absolute path,
 * and the installation's data directory reaches every child as JASON_DATA_DIR, over whatever the session's
 * environment says. Nothing but a `jason` command is ever started.
 */
export function runnerFor(installation: Extract<Installation, { ok: true }>, process: ProcessRun): Run {
  return async argv => {
    if (argv[0] !== 'jason') throw new Error('The strip starts no program but Jason.')
    return process([installation.executable, ...argv.slice(1)], { env: { JASON_DATA_DIR: installation.dataDir }, timeoutMs: commandTimeoutMs })
  }
}
