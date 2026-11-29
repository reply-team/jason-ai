// Which Jason the strip runs: the program and the data directory of the installation that placed the plugin, as
// that installation wrote them into `installation.json` beside `.claude-plugin/`. Never a `jason` found on the PATH
// and never the session's working directory: the strip of one installation reaches no other runtime on the machine.
//
// The file: {"executable": "<absolute path of the program>", "data_dir": "<absolute path>" | null | absent}.
// Absent `data_dir` means the program's own default, as a terminal that runs it would have it; other members are
// ignored, so a later installation may add some.

import type { Run, RunResult } from './decide-core'

/** The file's name, beside the plugin's `.claude-plugin/` folder. */
export const INSTALLATION_FILE = 'installation.json'

/** What the strip says, and draws no button for, when the file is absent or not its shape. */
export const NOT_SET_UP = 'Jason is not set up for this plugin: run jason skills install from the installation it belongs to.'

export type Installation =
  | { readonly ok: true; readonly executable: string; readonly dataDir: string | null }
  | { readonly ok: false; readonly sentence: string }

// A drive letter and a separator, or a POSIX root. A network share is refused: a program is never started from one.
const absolute = /^(?:[A-Za-z]:[\\/]|\/(?!\/))/
const plain = (value: string): boolean => !/[\u0000-\u001f]/.test(value)
const isAbsolutePath = (value: unknown): value is string =>
  typeof value === 'string' && value.length > 0 && absolute.test(value) && plain(value)

/** The installation the file names, or why the strip has none: null is a file that could not be read. */
export function installationOf(text: string | null): Installation {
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
  if (!isAbsolutePath(executable)) return refused
  if (dataDir !== undefined && dataDir !== null && !isAbsolutePath(dataDir)) return refused
  return { ok: true, executable, dataDir: dataDir ?? null }
}

/** How long one command may take: past it the child is killed, and a deciding press reads the item again. */
export const commandTimeoutMs = 60_000

/** What the strip hands the engine's process runner: the argv, and the variables set over the session's own. */
export type ProcessRun = (argv: readonly string[], init: { env?: Record<string, string>; timeoutMs: number }) => Promise<RunResult>

/**
 * The runner of the core over the installation's program: the core's `jason` becomes the program's absolute path,
 * and the data directory, when the installation names one, reaches the child as JASON_DATA_DIR. Nothing but a
 * `jason` command is ever started.
 */
export function runnerFor(installation: Extract<Installation, { ok: true }>, process: ProcessRun): Run {
  return async argv => {
    if (argv[0] !== 'jason') throw new Error('The strip starts no program but Jason.')
    const env = installation.dataDir === null ? undefined : { JASON_DATA_DIR: installation.dataDir }
    return process([installation.executable, ...argv.slice(1)], { ...(env ? { env } : {}), timeoutMs: commandTimeoutMs })
  }
}
