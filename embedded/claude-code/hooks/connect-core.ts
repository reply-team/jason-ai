// How the connect strip reads the provider's program and carries out the person's own acts on it: signing in, adding
// a mailbox or a LinkedIn account, and checking again. The strip under the Start card is the one place that names the
// provider and runs its program; Jason's runtime and its MCP server never do.
//
// The core: no engine and no drawing. It is handed how to find the program, how to run an argv, how to run the
// installation's own `jason` and how to open a link, so the rules are tested apart from any surface. Desktop's parsers
// and sentences are copied so the strip says what Jason Desktop's Reply card says; each block names the file of
// `desktop/src` or `ui/src/console` it was copied from. The plugin's files are carried inside the executable alone, so
// nothing of Desktop's is imported.
//
// The strip is about one Reply account, the one Jason Desktop's Reply card outside Accounts shows: the default account,
// else the profile `default`. Every run of the program but its version and its list of profiles names that account's
// profile, and nothing else: never a team, and never the profile the Reply CLI happens to be set to in its place.

import type { JasonConnectActs, JasonConnectChannel, JasonConnectFacts, JasonConnectPending } from '../types'
import type { Launch } from './connect-launch'
import type { Run, RunResult } from './decide-core'

export type Channel = JasonConnectChannel
export type Facts = JasonConnectFacts
export type Pending = JasonConnectPending

/** The provider's program, by the name it is installed under. */
export const PROGRAM = 'reply'

/** setup-model.ts, `replyMinimumVersion`: the oldest Reply CLI the Reply card's acts use. A guard holds the two equal. */
export const replyMinimumVersion = '0.25.0'
/** setup.ts:305: how long a browser sign-in may take. */
export const signInLimitMs = 5 * 60_000
/** reply-accounts.ts:15: how long one account verb may take. */
export const replyActLimitMs = 30_000
/** setup.ts:502: how long `reply --version` may take. */
export const versionLimitMs = 15_000
/** How long the system's opener may take to take a link. */
export const openLimitMs = 15_000
/** How long the busy mark holds: the longest act and a margin. Past it a mark is read as free, so a press that never
 * reached its end cannot hold the strip for the rest of the session. */
export const busyLimitMs = signInLimitMs + 60_000
/** The longest link handed to the opener. */
export const linkLimit = 2_048
/** The connections made and not finished yet that the state keeps, each name cut to a hundred characters. */
export const pendingKept = 20
/** The ones a row draws; the rest are counted in one line. */
export const pendingShown = 10

/** setup-model.ts, `replyChannels`: read one at a time, in the order the strip shows them. */
export const channels: readonly Channel[] = ['email', 'linkedin']

/** Runs an argv by no shell, with a limit; rejects when it cannot start or outlasts the limit. */
export type ProgramRun = (argv: readonly string[], timeoutMs: number) => Promise<RunResult>

/** What the core is handed: how to find the program, how to run an argv, how to run `jason`, and how to hand a link to the opener. */
export type Tools = {
  readonly find: () => Promise<Launch>
  readonly run: ProgramRun
  /** Runs `jason` with these arguments: the installation's own program and data directory (installation.ts, `runnerFor`). */
  readonly jason: Run
  /** Hands the link to the system's opener; whether it said it took it. The link is kept nowhere. */
  readonly open: (link: string) => Promise<boolean>
}

/** What one run came to; exit -1 when it could not be started or was stopped at its limit. */
type Ran = { readonly exit: number; readonly stdout: string; readonly stderr: string }

async function ran(tools: Tools, launch: Extract<Launch, { kind: 'found' }>, args: readonly string[], timeoutMs: number): Promise<Ran> {
  try {
    const result = await tools.run([launch.file, ...launch.prefix, ...args], timeoutMs)
    return { exit: result.exitCode, stdout: result.stdout, stderr: result.stderr }
  } catch {
    return { exit: -1, stdout: '', stderr: '' }
  }
}

// --- Reading the program -------------------------------------------------------------------------------------------

/** setup-model.ts, `versionIn`. */
export function versionIn(text: string): string | null {
  return /\d+\.\d+\.\d+/.exec(text)?.[0] ?? null
}

export function versionAtLeast(found: string, wanted: string): boolean {
  const parts = (version: string) => version.split('.').map(Number)
  const [a, b] = [parts(found), parts(wanted)]
  for (let index = 0; index < 3; index++) {
    const difference = (a[index] ?? 0) - (b[index] ?? 0)
    if (difference !== 0) return difference > 0
  }
  return true
}

/** Text the program wrote, without its control characters: a line break or an escape is never drawn as it came. */
export const plainText = (value: string): string => value.replace(/[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/gu, ' ').replace(/ {2,}/g, ' ').trim()

/** setup-model.ts, `parseReplyAuth`: `reply auth status --json`. */
export function parseAuth(stdout: string): { signedIn: boolean; user: string | null } {
  try {
    const raw = JSON.parse(stdout) as { authenticated?: unknown; user?: { username?: unknown } }
    const user = typeof raw.user?.username === 'string' && raw.user.username.length <= 200 ? plainText(raw.user.username) || null : null
    return { signedIn: raw.authenticated === true, user }
  } catch {
    return { signedIn: false, user: null }
  }
}

/**
 * setup-model.ts, `readReplyAuth`: the sign-in, or null where `auth status` printed no answer: it prints its
 * object and ends 0 for a sign-in and 1 for none, and every failure (a store it cannot read, a time limit) ends with no
 * object on stdout.
 */
export function readAuth(result: Ran): { signedIn: boolean; user: string | null } | null {
  if (result.exit !== 0 && result.exit !== 1) return null
  try {
    const raw: unknown = JSON.parse(result.stdout)
    if (typeof raw !== 'object' || raw === null || typeof (raw as { authenticated?: unknown }).authenticated !== 'boolean') return null
  } catch {
    return null
  }
  return parseAuth(result.stdout)
}

/** reply-cli's code for a run that names a profile it does not hold (src/profile.ts, `resolve_profile`), with exit 2. */
const unheldCode = 'usage.profile'

/** The arguments that make one run act as the account, before the command's own (accounts.ts:358, `accountArguments`). */
export const asAccount = (profile: string, args: readonly string[]): readonly string[] => ['--profile', profile, ...args]

/**
 * accounts.ts:280-312 (`readRoutes`, `defaultAccount`), as setup.ts:661-663 (`actingOf`) takes the one card outside
 * Accounts: from `jason route list`, the profile of the Reply account Jason uses. A global default to `reply` names
 * its binding's profile; one whose binding names none follows the profile the Reply CLI is set to (`unnamed`); with no
 * global default, or one to another plugin, it is the profile `default`. Null where the routes were not read: an exit
 * other than 0, or an answer without `global.default`.
 */
export function defaultProfileOf(result: Ran): { profile: string } | 'unnamed' | null {
  if (result.exit !== 0) return null
  const raw = objectOf(result.stdout)
  const global = raw?.['global']
  if (typeof global !== 'object' || global === null || Array.isArray(global) || !('default' in global)) return null
  const fallback = (global as Record<string, unknown>)['default']
  if (fallback === null) return { profile: 'default' }
  if (typeof fallback !== 'object' || Array.isArray(fallback) || text((fallback as Record<string, unknown>)['plugin_id']) === null) return null
  const route = fallback as Record<string, unknown>
  if (route['plugin_id'] !== 'reply') return { profile: 'default' }
  const binding = route['binding']
  const named = typeof binding === 'object' && binding !== null && !Array.isArray(binding) ? text((binding as Record<string, unknown>)['profile']) : null
  return named === null ? 'unnamed' : { profile: named }
}

/**
 * From `jason route resolve` for one campaign's sends on a channel: the profile of the Reply account they go through,
 * `unnamed` where the route to `reply` names none and so follows the one the Reply CLI is set to, `other` where another
 * plugin sends them or no route does. Null where it was not read.
 */
export function sendingProfileOf(result: Ran): { profile: string } | 'unnamed' | 'other' | null {
  const raw = objectOf(result.stdout)
  if (result.exit !== 0) {
    const error = raw?.['error']
    return typeof error === 'object' && error !== null && (error as Record<string, unknown>)['code'] === 'no_route' ? 'other' : null
  }
  const plugin = text(raw?.['plugin_id'])
  if (plugin === null) return null
  if (plugin !== 'reply') return 'other'
  const binding = raw?.['binding']
  const named = typeof binding === 'object' && binding !== null && !Array.isArray(binding) ? (binding as Record<string, unknown>)['profile'] : null
  // A blank name is no name to follow another account by: it is kept, and refused by its shape.
  return typeof named === 'string' ? { profile: named } : 'unnamed'
}

/** accounts.ts:43-59 (`readProfiles`): the profile `reply profile list --json` says the Reply CLI is set to, or null. */
export function currentProfileOf(result: Ran): string | null {
  if (result.exit !== 0) return null
  const raw = objectOf(result.stdout)
  return Array.isArray(raw?.['available']) ? text(raw['current']) : null
}

/** setup-model.ts, `channelAbsentCode`: the CLI's code for a channel the account's plan or role does not include. */
const channelAbsentCode = 'access.feature_unavailable'

/**
 * setup-model.ts, `readReplyChannel`: one channel's `account list`, read only to learn whether the channel is there. The accounts
 * themselves are the Start card's, read by Jason for the campaign; the strip draws none of them.
 */
export function channelRead(result: Ran): 'listed' | 'absent' | 'unread' {
  if (result.exit === 0) {
    try {
      return Array.isArray((JSON.parse(result.stdout) as { items?: unknown }).items) ? 'listed' : 'unread'
    } catch {
      return 'unread'
    }
  }
  if (result.exit !== 1) return 'unread'
  const last = result.stderr.split(/\r?\n/).map(line => line.trim()).filter(line => line !== '').pop()
  try {
    const code = (JSON.parse(last ?? '') as { error?: { code?: unknown } }).error?.code
    return code === channelAbsentCode ? 'absent' : 'unread'
  } catch {
    return 'unread'
  }
}

export type ReplyProvider = 'gmail' | 'office365'
export type ConnectRequest = { readonly channel: 'linkedin'; readonly name: string } | { readonly channel: 'email'; readonly provider: ReplyProvider }

/** reply-cli-account.ts:42-45: the name is one argument with its flag, so no name can be read as another option. */
export function connectArguments(request: ConnectRequest): readonly string[] {
  if (request.channel === 'linkedin') return ['account', 'connect', '--channel', 'linkedin', `--name=${request.name}`, '--json']
  return ['account', 'connect', '--channel', 'email', '--provider', request.provider, '--json']
}

/** reply-cli-account.ts:53. */
export const pendingArguments = (channel: Channel): readonly string[] => ['account', 'pending', '--channel', channel, '--json']

/** reply-cli-account.ts:16-31: the codes Desktop does something with. */
const codes = {
  emailAccountNotFound: 'email_account.not_found',
  emailAccountLimitReached: 'email_account.limit_reached',
  emailAccountNoFreeMailboxSlots: 'email_account.no_free_mailbox_slots',
  linkedInAccountNotFound: 'linkedin.account_not_found',
  linkedInInvalidCookie: 'linkedin.invalid_cookie',
  linkedInAccountLimitReached: 'linkedin.account_limit_reached',
  accountStatusUnknown: 'account.status_unknown',
  accountStatusChanged: 'account.status_changed',
  accountPauseUnavailable: 'account.pause_unavailable',
  accessFeatureUnavailable: 'access.feature_unavailable',
  outcomeUnknown: 'outcome.unknown',
} as const

export type Ending = { kind: 'done'; stdout: string } | { kind: 'refused'; code: string | null } | { kind: 'unknown' } | { kind: 'unreached' }

const codeShape = /^[a-z][a-z0-9_]*(?:\.[a-z0-9_]+)*$/

/** reply-cli-account.ts:82-93: how a verb ended, read from its exit code and its own print, never from its words. */
export function endingOf(result: Ran): Ending {
  if (result.exit === 0) return { kind: 'done', stdout: result.stdout }
  if (result.exit === 3) return { kind: 'unknown' }
  if (result.exit !== 1 && result.exit !== 2) return { kind: 'unreached' }
  const last = result.stderr.split(/\r?\n/).map(line => line.trim()).filter(line => line !== '').pop()
  try {
    const code = (JSON.parse(last ?? '') as { error?: { code?: unknown } }).error?.code
    return { kind: 'refused', code: typeof code === 'string' && code.length <= 64 && codeShape.test(code) ? code : null }
  } catch {
    return { kind: 'refused', code: null }
  }
}

function objectOf(stdout: string): Record<string, unknown> | null {
  try {
    const raw: unknown = JSON.parse(stdout.trim())
    return typeof raw === 'object' && raw !== null && !Array.isArray(raw) ? (raw as Record<string, unknown>) : null
  } catch {
    return null
  }
}

const positive = (value: unknown): number | null => (typeof value === 'number' && Number.isSafeInteger(value) && value > 0 ? value : null)
const text = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null)

/**
 * reply-cli-account.ts:122-130: what `account connect` printed, or null for a print of any other shape; only a
 * `connection_link` is a link. The link is the person's secret: it goes to the opener and nowhere else.
 */
export function readLink(stdout: string): string | null {
  const raw = objectOf(stdout)
  if (raw === null) return null
  const { channel, link, kind } = raw
  if ((channel !== 'email' && channel !== 'linkedin') || typeof link !== 'string' || link === '') return null
  if ((kind !== 'connect' && kind !== 'reconnect') || raw['link_kind'] !== 'connection_link') return null
  return link
}

/** reply-cli-account.ts:143-164: `account pending`, which never prints a link. */
export function readPending(stdout: string): Pending[] | null {
  const items = objectOf(stdout)?.['items']
  if (!Array.isArray(items)) return null
  const rows: Pending[] = []
  for (const item of items) {
    if (typeof item !== 'object' || item === null) continue
    const row = item as Record<string, unknown>
    const channel = row['channel']
    if (positive(row['id']) === null || (channel !== 'email' && channel !== 'linkedin')) continue
    const kind = row['kind']
    rows.push({
      channel,
      // Bounded where it is kept: no control character, a hundred characters at most.
      name: [...plainText(text(row['name']) ?? '')].slice(0, 100).join(''),
      kind: kind === 'connect' || kind === 'reconnect' ? kind : null,
      expiresAt: text(row['expires_at']),
      expired: row['expired'] === true,
    })
  }
  return rows
}

const nothing: Omit<Facts, 'program'> = {
  refused: null, version: null, account: null, linkedInAccount: null, notRead: [], unheld: false, nameRefused: false, signedIn: false, user: null, absent: [], unread: [], pending: [], pendingUnread: [], pendingMore: 0,
}

/**
 * Whether the strip shows a profile's name and names it to the program: not blank, and holding no control character or
 * line break, which a line cannot show as it is. A name beginning with a hyphen is taken: the Reply CLI reads the value of
 * `--profile` whatever it begins with, and Jason Desktop takes whatever name a route gives (accounts.ts `profileOf`).
 */
export const takenName = (name: string): boolean => name.trim() !== '' && !/[\p{Cc}\p{Zl}\p{Zp}]/u.test(name)

/** The longest name a route's binding takes for a profile (the Reply package's binding schema). */
const profileLimit = 64

/** Which account the strip is about, and LinkedIn's where the campaign sends that through another; null where it was not read. */
type About = { readonly account: string; readonly linkedIn: string | null } | null

/**
 * The Reply account a campaign's sends go through, learned afresh from Jason's own `route resolve` for each channel: email's,
 * or LinkedIn's where Reply sends LinkedIn alone. `none` where Reply sends neither: the strip is then about Jason's default.
 */
async function sendingAccountOf(tools: Tools, launch: Extract<Launch, { kind: 'found' }>, campaign: string, together: boolean): Promise<About | 'none'> {
  const resolving = async (channel: Channel) => {
    try {
      const result = await tools.jason(['jason', 'route', 'resolve', '--campaign', campaign, '--operation', 'message.send', '--channel', channel])
      return sendingProfileOf({ exit: result.exitCode, stdout: result.stdout, stderr: result.stderr })
    } catch {
      return null
    }
  }
  const begun = together ? channels.map(resolving) : []
  const found = []
  for (const [at, channel] of channels.entries()) found.push(await (begun[at] ?? resolving(channel)))
  if (found.includes(null)) return null
  if (found.every(each => each === 'other')) return 'none'
  const current = found.includes('unnamed') ? currentProfileOf(await ran(tools, launch, ['profile', 'list', '--json'], replyActLimitMs)) : null
  if (found.includes('unnamed') && current === null) return null
  const [email = null, linkedIn = null] = found.map(each => (each === 'unnamed' ? current : typeof each === 'object' ? each?.profile ?? null : null))
  const account = email ?? linkedIn
  // A name that begins with a dash would read as an option of the program: it is handed to no run.
  return account === null || account.startsWith('-') ? null : { account, linkedIn: linkedIn !== null && linkedIn !== account ? linkedIn : null }
}

/**
 * The profile of the Reply account the strip is about, learned afresh: Jason's global default from the installation's
 * `jason route list`, and for one whose binding names no profile the one the Reply CLI is set to. Null where either
 * read failed: then no profile is named, and none is read in its place.
 */
async function accountOf(tools: Tools, launch: Extract<Launch, { kind: 'found' }>): Promise<string | null> {
  let said: Ran
  try {
    const result = await tools.jason(['jason', 'route', 'list'])
    said = { exit: result.exitCode, stdout: result.stdout, stderr: result.stderr }
  } catch {
    return null
  }
  const named = defaultProfileOf(said)
  if (named !== 'unnamed') return named?.profile ?? null
  return currentProfileOf(await ran(tools, launch, ['profile', 'list', '--json'], replyActLimitMs))
}

/** The facts of a read not done in time: nothing is known of the accounts, and Check again alone is offered. */
export const outOfTime: Facts = { ...nothing, program: 'current', notRead: ['time'] }

/**
 * One read of the program, as Desktop's Reply card reads it (setup.ts:1036-1124, `#reply`): its version; for a current
 * program, which Reply account Jason uses and its sign-in; and for one signed in, each channel and its connections
 * waiting to be finished. A program below the minimum is asked nothing of an account, as Desktop asks it nothing.
 *
 * `together`, at the model's call, makes the last four runs, both channels' accounts and connections, side by side: none
 * needs another's answer, and the row waits for them all. They may find the sign-in due for a refresh at once; the Reply
 * CLI refreshes it one process at a time, from the oldest version the strip takes on. A press makes one run at a time.
 * `campaign`, the agent of the Start card above, makes it a read of the account that agent sends through.
 */
export async function readFacts(tools: Tools, together = false, campaign: string | null = null): Promise<Facts> {
  const launch = await tools.find()
  if (launch.kind === 'missing') return { ...nothing, program: 'missing' }
  if (launch.kind === 'refused') return { ...nothing, program: 'refused', refused: launch.sentence }
  const said = await ran(tools, launch, ['--version'], versionLimitMs)
  // A run that could not start and one that outlasted its limit end alike, so neither is said to be "not installed".
  if (said.exit === -1) return { ...nothing, program: 'unrun' }
  const version = versionIn(said.stdout)
  if (version === null || !versionAtLeast(version, replyMinimumVersion)) return { ...nothing, program: 'below', version }
  const sending = campaign === null ? 'none' : await sendingAccountOf(tools, launch, campaign, together)
  if (sending === null) return { ...nothing, program: 'current', version, notRead: ['sending'] }
  const account = sending === 'none' ? await accountOf(tools, launch) : sending.account
  if (account === null) return { ...nothing, program: 'current', version, notRead: ['account'] }
  const linkedInAccount = sending === 'none' ? null : sending.linkedIn
  if (!takenName(account) || (sending !== 'none' && account.length > profileLimit)) return { ...nothing, program: 'current', version, nameRefused: true }
  const status = await ran(tools, launch, asAccount(account, ['auth', 'status', '--json']), replyActLimitMs)
  const ending = status.exit === 2 ? endingOf(status) : null
  // A profile the Reply CLI does not hold is not signed in: Jason Desktop makes it at its own sign-in.
  if (ending?.kind === 'refused' && ending.code === unheldCode) return { ...nothing, program: 'current', version, account, linkedInAccount, unheld: true }
  const auth = readAuth(status)
  if (auth === null) return { ...nothing, program: 'current', version, account, linkedInAccount, notRead: ['auth'] }
  const facts = { ...nothing, program: 'current', version, account, linkedInAccount, signedIn: auth.signedIn, user: auth.user } as const
  if (!auth.signedIn) return facts
  const absent: Channel[] = []
  const unread: Channel[] = []
  const pending: Pending[] = []
  const pendingUnread: Channel[] = []
  // One read per channel: without --channel a channel the plan or role lacks fails the whole command.
  const listing = (channel: Channel) => ran(tools, launch, asAccount(account, ['account', 'list', '--channel', channel, '--json']), replyActLimitMs)
  const waiting = (channel: Channel) => ran(tools, launch, asAccount(account, pendingArguments(channel)), replyActLimitMs)
  // Begun together, and read below in the channels' own order, whichever ends first; `ran` never rejects.
  const lists = together ? channels.map(listing) : []
  const waits = together ? channels.map(waiting) : []
  for (const [at, channel] of channels.entries()) {
    const listed = channelRead(await (lists[at] ?? listing(channel)))
    if (listed === 'absent') absent.push(channel)
    else if (listed === 'unread') unread.push(channel)
  }
  for (const [at, channel] of channels.entries()) {
    if (absent.includes(channel) || unread.includes(channel)) continue
    const ending = endingOf(await (waits[at] ?? waiting(channel)))
    const rows = ending.kind === 'done' ? readPending(ending.stdout) : null
    // A read that failed is said, never drawn as none waiting.
    if (rows === null) pendingUnread.push(channel)
    else pending.push(...rows.filter(row => row.channel === channel))
  }
  // Bounded in number where it is kept: the first ones, and how many more there are.
  return { ...facts, absent, unread, pending: pending.slice(0, pendingKept), pendingUnread, pendingMore: Math.max(0, pending.length - pendingKept) }
}

// --- Desktop's sentences (reply-senders.ts, connect.ts) ---------------------------------------------------------------

/** reply-senders.ts:29-53, the ones the strip's acts can end with. "The desktop" names itself there; here, Jason. */
export const sentences = {
  badName: 'Name the LinkedIn account in one line of up to 100 characters.',
  busy: 'Another act on a Reply account is going; wait for it.',
  signedOut: 'The LinkedIn account is signed out of LinkedIn, so Reply did not do it: reconnect it first.',
  outcomeUnknown: 'Reply did not say how that ended; the list is read again to show where it stands.',
  stateChanged: 'Its state changed meanwhile, so nothing was changed; the list is read again.',
  stateUnknown: 'Reply gave it a state Jason does not know, so nothing was changed; the list is read again.',
  pauseUnavailable: 'Reply cannot pause this LinkedIn account from the status it is in.',
  accountGone: 'Reply no longer has that mailbox or LinkedIn account; the list is read again.',
  mailboxLimit: 'This Reply account has reached the number of mailboxes its plan allows.',
  mailboxSeat: 'One more mailbox would need another paid seat in Reply.',
  linkedInLimit: 'This Reply account has reached the number of LinkedIn accounts its plan allows.',
  notInPlan: 'This Reply account’s plan or role does not include that.',
  unreached: 'The Reply CLI did not answer in time, or could not be run; try again.',
  unreachedWrite: 'The Reply CLI did not answer in time, or could not be run; the list is read again to show whether it was done.',
  badLink: 'The Reply CLI answered a link Jason does not open; the list is read again.',
  notOpened: 'The browser could not be asked to open the link; the list is read again.',
  signInFailed: 'Reply did not sign in.',
} as const

/** reply-senders.ts:56-57. */
const otherRefusal = (code: string | null): string =>
  code === null ? 'Reply did not do it, and the Reply CLI gave no code.' : `Reply did not do it: the Reply CLI answered ${code}.`

/** reply-senders.ts:60-61. */
export const belowMinimumSentence = (minimum: string): string =>
  `Managing Reply accounts here needs the Reply CLI ${minimum} or later: update the Reply CLI.`

/** connect.ts:995-1007: a program that is not found. */
export const notFoundSentence = 'The Reply CLI was not found.'

/** A program started by its name that could not be run, or did not answer its version in time. */
export const unrunSentence = 'The Reply CLI could not be run: it is not installed, or it did not answer in time.'

/** setup-model.ts, `programInstalls`: how the program is installed. */
export const installCommand = 'npm install -g reply-cli'

/** reply-accounts.ts:62-71: one plain line of one to a hundred characters, trimmed. */
export function linkedInNameProblem(value: unknown): string | null {
  if (typeof value !== 'string') return sentences.badName
  const name = value.trim()
  const length = [...name].length
  if (length === 0 || length > 100 || /[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/u.test(name)) return sentences.badName
  return null
}

/** An act that ended without its effect: the sentence, and whether the strip reads the program again. */
type Refusal = { readonly refused: string; readonly reread: boolean }

const planLimits: Readonly<Record<string, string>> = {
  [codes.emailAccountLimitReached]: sentences.mailboxLimit,
  [codes.emailAccountNoFreeMailboxSlots]: sentences.mailboxSeat,
  [codes.linkedInAccountLimitReached]: sentences.linkedInLimit,
  [codes.accessFeatureUnavailable]: sentences.notInPlan,
}

const rereads: Readonly<Record<string, string>> = {
  [codes.outcomeUnknown]: sentences.outcomeUnknown,
  [codes.accountStatusChanged]: sentences.stateChanged,
  [codes.accountStatusUnknown]: sentences.stateUnknown,
  [codes.accountPauseUnavailable]: sentences.pauseUnavailable,
  [codes.emailAccountNotFound]: sentences.accountGone,
  [codes.linkedInAccountNotFound]: sentences.accountGone,
}

/** reply-accounts.ts:117-135, for `connect`, the one account verb the strip runs: a write. */
export function connectRefusal(ending: Exclude<Ending, { kind: 'done' }>): Refusal {
  if (ending.kind === 'unknown') return { refused: sentences.outcomeUnknown, reread: true }
  if (ending.kind === 'unreached') return { refused: sentences.unreachedWrite, reread: true }
  const code = ending.code
  if (code === null) return { refused: otherRefusal(null), reread: false }
  if (code === codes.linkedInInvalidCookie) return { refused: sentences.signedOut, reread: false }
  if (Object.hasOwn(rereads, code)) return { refused: rereads[code]!, reread: true }
  if (Object.hasOwn(planLimits, code)) return { refused: planLimits[code]!, reread: false }
  return { refused: otherRefusal(code), reread: false }
}

/** reply-accounts.ts:144-148, exactly. */
function isHostName(host: string): boolean {
  if (host === '' || host.startsWith('[') || !host.includes('.')) return false
  const last = host.slice(host.lastIndexOf('.') + 1)
  return last !== '' && !/^[0-9]+$/.test(last) && !/^0x/i.test(last)
}

/** reply-accounts.ts:154-163, exactly: https, a host name, no user, password or port, printable ASCII only. */
export function isOpenableLink(value: unknown): value is string {
  if (typeof value !== 'string' || !/^[\x21-\x7e]+$/.test(value)) return false
  let url: URL
  try {
    url = new URL(value)
  } catch {
    return false
  }
  return url.protocol === 'https:' && url.username === '' && url.password === '' && url.port === '' && isHostName(url.hostname)
}

/**
 * A program's own words, else the sentence: the last line it wrote, never long, with no control character, and with
 * anything shaped like a link said as "(a link)", since a sign-in's words may carry its own address or code. Desktop
 * shows the last 1,000 characters of the whole text (setup.ts:365-367); the strip keeps one line.
 */
export function words(result: { readonly stdout: string; readonly stderr: string }, otherwise: string): string {
  const said = (result.stderr.trim() || result.stdout.trim()).split(/\r?\n/).map(line => line.trim()).filter(Boolean).pop()
  const plain = plainText((said ?? '').replace(/\S+:\/\/\S+/g, '(a link)')).slice(0, 300)
  return plain === '' ? otherwise : plain
}

/** connect.ts:92-95: text the strip did not write, cut to forty characters. */
export const cap = (value: string): string => {
  const characters = [...value]
  return characters.length > 40 ? `${characters.slice(0, 40).join('')}…` : value
}

/** connect.ts:443-447: `2026-11-19 04:59 UTC`; null for one that is not a moment. */
function momentOf(value: string | null): string | null {
  if (value === null) return null
  const at = new Date(/(?:Z|[+-]\d{2}:\d{2})$/.test(value) ? value : `${value}Z`)
  return Number.isNaN(at.getTime()) ? null : `${at.toISOString().slice(0, 16).replace('T', ' ')} UTC`
}

/** connect.ts:523-524: what a link connects, by its channel. */
const linkedSender = (channel: Channel): string => (channel === 'linkedin' ? 'LinkedIn account' : 'mailbox')

/** connect.ts:1047-1057: a connection made and not finished yet, its name, its state and its pill. */
export function pendingWords(row: Pending): { name: string; state: string; pill: string } {
  const until = momentOf(row.expiresAt)
  return {
    name: cap(row.name || (row.kind === 'reconnect' ? 'A reconnect' : `A new ${linkedSender(row.channel)}`)),
    state: row.expired ? 'Its link expired' : until ? `Link valid until ${until}` : 'Waiting to be finished',
    pill: row.expired ? 'Expired' : 'Waiting',
  }
}

/** connect.ts:1721-1722. */
export const pendingHint = 'A link here is not shown again: connect the mailbox or LinkedIn account again to make a new link.'

/** What the strip says, and the model is told, where the card's agent sends LinkedIn through another Reply account. */
export const otherLinkedIn = (profile: string): string =>
  `This agent’s LinkedIn messages go through ${replyAccount(profile)}: sign it in and connect it on Jason Desktop’s Accounts page.`

/** connect.ts:334-352 (`unlisted`): one line for each channel that was not listed, then each whose links still waiting were not read. */
export function unlistedLines(facts: Facts): string[] {
  return [
    ...(facts.linkedInAccount === null ? [] : [otherLinkedIn(facts.linkedInAccount)]),
    ...facts.absent.map(channel => `This Reply account has no ${channel === 'linkedin' ? 'LinkedIn' : 'email'}.`),
    ...facts.unread.map(channel => `${channel === 'linkedin' ? 'LinkedIn accounts' : 'Mailboxes'} could not be read. Check again.`),
    ...facts.pendingUnread.map(channel => `${channel === 'linkedin' ? 'LinkedIn' : 'Email'} links still waiting could not be read. Check again.`),
  ]
}

// --- What the strip draws -------------------------------------------------------------------------------------------

/** connect.ts:1571: what the strip says where which Reply account Jason uses could not be read. */
export const ACCOUNT_UNREAD = 'Which Reply account is the default could not be read.'

/** The same under a Start card, of the account its agent sends through. */
export const SENDING_UNREAD = 'Which Reply account this agent sends through could not be read.'

/** What the strip says where the Reply account Jason uses has a name it does not take (`takenName`); `TOLD`, to the model. */
export const ACCOUNT_NAME_REFUSED = 'The Reply account Jason uses has a name that is blank or holds a control character or a line break, which cannot be shown here, so nothing is run for it. Sign it in and connect its mailboxes and LinkedIn accounts on Jason Desktop’s Accounts page.'
const ACCOUNT_NAME_REFUSED_TOLD = 'The Reply account Jason uses has a name that is blank or holds a control character or a line break, which cannot be shown here, so nothing is run for it. The person signs it in and connects its mailboxes and LinkedIn accounts on Jason Desktop’s Accounts page.'

/** How long the read of the accounts may hold back a row that draws Go too, all its runs together. */
export const startReadLimitMs = 5_000

/** What the strip says where that read was not done in time, naming no culprit: the Reply CLI or Jason's own read of its routes. */
export const OUT_OF_TIME = 'The accounts were not read within five seconds.'

/** Beside it, only where Check again is drawn. */
export const CHECK_READS = 'Check again reads them.'

/** The line for facts that name no account: its name refused, or which it is not read; `told`, as the model is told it. */
const noAccount = (facts: Facts, told: boolean): string => (facts.notRead.includes('time') ? OUT_OF_TIME : facts.notRead.includes('sending') ? SENDING_UNREAD : !facts.nameRefused ? ACCOUNT_UNREAD : told ? ACCOUNT_NAME_REFUSED_TOLD : ACCOUNT_NAME_REFUSED)

/** What the strip says under a Reply account the Reply CLI does not hold; `told`, what the model is told. */
export const UNHELD = 'Sign it in on Jason Desktop’s Accounts page, which also adds it to the Reply CLI.'
const UNHELD_TOLD = 'The person signs it in on Jason Desktop’s Accounts page, which also adds it to the Reply CLI.'

/** A Reply account as a sentence names it, by its profile's name (accounts.ts:420). */
export const replyAccount = (profile: string): string => `Reply account “${cap(plainText(profile))}”`

/** The account's state after its name; `told`, as the model is told it, which never names the login. */
function accountState(facts: Facts, told: boolean): string {
  if (facts.notRead.includes('auth')) return 'the sign-in could not be read.'
  if (facts.unheld) return `not signed in. ${told ? UNHELD_TOLD : UNHELD}`
  if (!facts.signedIn) return 'not signed in.'
  return facts.user === null || told ? 'signed in.' : `signed in as ${cap(facts.user)}.`
}

/** The strip's one line of the program's state. A program that is missing, refused or too old is this line and no button. */
export function stateLine(facts: Facts): string {
  if (facts.program === 'missing') return notFoundSentence
  if (facts.program === 'unrun') return unrunSentence
  if (facts.program === 'refused') return facts.refused ?? 'The Reply CLI was found and not started.'
  if (facts.program === 'below') return belowMinimumSentence(replyMinimumVersion)
  if (facts.account === null) return noAccount(facts, false)
  return `${replyAccount(facts.account)}: ${accountState(facts, false)}`
}

/** A button of the strip, by the key it is drawn under. */
export type Act = 'sign-in' | 'add-gmail' | 'add-outlook' | 'add-linkedin' | 'check'

/**
 * Desktop's buttons for these facts: none for a program that is missing, refused or too old; "Sign in with Reply" and
 * "Check again" for one that is signed out; the add buttons of each channel the account has, and "Check again", for
 * one that is signed in. Where which Reply account Jason uses, or its sign-in, could not be read, its name is one Jason
 * Desktop would not take, or the Reply CLI does not hold it, "Check again" alone: an act there would reach an account the
 * strip cannot name, or replace a sign-in it cannot see (connect.ts:1794-1801).
 */
export function actsOf(facts: Facts): readonly Act[] {
  // A program that could not be run may answer later: the row keeps Check again.
  if (facts.program === 'unrun') return ['check']
  if (facts.program !== 'current') return []
  if (facts.account === null || facts.notRead.length > 0 || facts.unheld) return ['check']
  if (!facts.signedIn) return ['sign-in', 'check']
  const acts: Act[] = []
  if (!facts.absent.includes('email')) acts.push('add-gmail', 'add-outlook')
  // An agent that sends LinkedIn through another account gets no button that would add one to this account.
  if (!facts.absent.includes('linkedin') && facts.linkedInAccount === null) acts.push('add-linkedin')
  acts.push('check')
  return acts
}

/** Each button's words, as Desktop's Reply card has them. */
export const actWords: Readonly<Record<Act, string>> = {
  'sign-in': 'Sign in with Reply',
  'add-gmail': 'Add Gmail',
  'add-outlook': 'Add Outlook',
  'add-linkedin': 'Add LinkedIn',
  check: 'Check again',
}

/** What the person does once a link opened in their browser. */
export const finishInBrowser = 'Finish in your browser, then Check again.'

/** What the strip says in place of its buttons on a surface that draws none. */
export const NO_BUTTONS_HERE = 'No account buttons are drawn here: sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop’s Accounts page.'

/** What the strip says on the desktop app where the session does not run on the computer in front of the person. */
export const NOT_HERE = 'No account buttons are drawn here: this session does not run on the computer in front of you, so a link would open elsewhere. Sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop’s Accounts page.'

/** What the strip says under its buttons: which computer's browser a link opens in. */
export const HERE_LINE = 'A link opens in the browser of the computer this session runs on.'

/** The platforms whose browser the module can open a link in. */
export const openingPlatforms: readonly string[] = ['windows', 'macos', 'linux']

/**
 * Whether the person sits at the computer the session runs on, as far as the session's facts can say: not on the
 * hosted server, not reached over SSH, and on a platform whose browser the module can open. What it cannot know (a
 * session reached by other means) is a limit the README names.
 */
export function isThisMachine(info: { readonly platform?: string; readonly isHosted?: boolean }, ssh: boolean): boolean {
  return info.isHosted !== true && !ssh && info.platform !== undefined && openingPlatforms.includes(info.platform)
}

/**
 * Whether a busy mark, the moment an act began, still holds at `now`. A mark read as later than now is no act under
 * way: a clock set back must not hide the strip's buttons until it catches up.
 */
export const isBusyAt = (mark: number, now: number): boolean => mark > 0 && now >= mark && now - mark < busyLimitMs

/**
 * How long every button of the strip is held back after the strip's last act ended. A row drawn again after an act
 * can put another button under the pointer (Add Outlook where Check again stood, say), and a second click the person
 * aimed at the first must never press it: Add Gmail and Add Outlook make a connection link at the provider and open a
 * browser. A press a second later costs the person nothing, Check again's included.
 */
export const actWaitMs = 1_000

/**
 * The strip's acts, whichever row they came from, in the engine clock's milliseconds: when the one under way began
 * (the busy mark) and when the last one ended; 0 for none of either.
 */
export type Acts = JasonConnectActs

export const noActs: Acts = { began: 0, ended: 0 }

const isMoment = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && value >= 0

/**
 * The strip's mark as it is stored, read by its shape alone: two moments, or no act at all. Anything else (a value
 * another writer left, or one of another shape kept under the same tag) reads as `noActs`, so no stored value can hold
 * the strip's buttons, a missing end that `mayPressAfter` would read as a wait that never passes included. Every read of
 * the mark goes through it.
 */
export function actsFrom(value: unknown): Acts {
  if (value === null || typeof value !== 'object' || Array.isArray(value)) return noActs
  const { began, ended } = value as { began?: unknown; ended?: unknown }
  return isMoment(began) && isMoment(ended) ? { began, ended } : noActs
}

/**
 * Whether a press at `now` is past the wait after the strip's last act, as `mayDecideAt` is for the decide strip: no
 * act has ended yet, or `actWaitMs` has passed since the last one did. A press inside the wait starts nothing and leaves
 * the row as it stands. Unlike the decide strip, where a press by a clock read as earlier decides nothing and only sets
 * the strip's moment back (`isSetBack`), here such a clock lets the press through: this strip has no Cancel, its state
 * outlives a reload, and what its wait guards is mild (a link opened, a read), so a clock set back must not kill its
 * buttons.
 */
export const mayPressAfter = (ended: number, now: number): boolean => ended <= 0 || now < ended || now - ended >= actWaitMs

/** The last press's line as a row draws it: the "another act is going" line only while one is. */
export const shownLine = (line: string | null, busy: boolean): string | null => (line === sentences.busy && !busy ? null : line)

/** What a row says of the connections it does not draw. */
export const morePending = (facts: Facts): string | null => {
  const hidden = Math.max(0, facts.pending.length - pendingShown) + facts.pendingMore
  return hidden === 0 ? null : `${hidden} more ${hidden === 1 ? 'is' : 'are'} not shown.`
}

/** What a row says whose call this session never recorded, or whose call did not go through. */
export const NO_CALL = 'These buttons belonged to a call this session does not hold: ask for the Start card again.'

/** What the answer ends with where the Reply CLI is to be installed, updated or started and the strip called again. */
export const REPAIR_OR_END = ' Do that now, or end with a short line of text to the person that says so.'

/** What the strip says where the read of the accounts failed whole: Go and Refresh, which stand apart, are not touched by it. */
export const NOT_READ = 'The account buttons could not be drawn: sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop’s Accounts page.'

/** The one sentence the model is answered with: the program's state, and where the person's buttons are. */
export function answerSentence(facts: Facts | null, gate: { readonly unset: string | null; readonly desktop: boolean; readonly here: boolean }): string {
  if (gate.unset !== null || facts === null) return `No account buttons are drawn: ${gate.unset ?? 'nothing was read.'}`
  const never = 'You are told in a sentence when the person signs in or checks again; never run these steps yourself.'
  if (facts.program === 'missing') {
    return `The Reply CLI is not installed: install it with ${installCommand} (it needs Node.js and npm), then call this tool again.`
  }
  if (facts.program === 'unrun') {
    return `${unrunSentence} If it is not installed, install it with ${installCommand} (it needs Node.js and npm); then call this tool again.`
  }
  if (facts.program === 'refused') return `${stateLine(facts)} No account buttons are drawn.`
  if (facts.program === 'below') {
    return `The Reply CLI ${facts.version ?? '(its version could not be read)'} is older than ${replyMinimumVersion}, the oldest Jason uses: update it with ${installCommand}, then call this tool again.`
  }
  const total = facts.pending.length + facts.pendingMore
  const waiting = total === 0 ? '' : ` ${total} connection${total === 1 ? '' : 's'} made and not finished yet.`
  const absent = facts.absent.map(channel => ` This Reply account has no ${channel === 'linkedin' ? 'LinkedIn' : 'email'}.`).join('')
  // The model is told the Reply account and whether it is signed in, never as whom: the login stays in the drawing.
  const said = facts.account === null ? noAccount(facts, true) : `${replyAccount(facts.account)}: ${accountState(facts, true)}`
  const state = `${said}${waiting}${absent}${facts.linkedInAccount === null ? '' : ` ${otherLinkedIn(facts.linkedInAccount)}`}`
  const elsewhere = 'the person signs in and connects mailboxes and LinkedIn accounts on Jason Desktop’s Accounts page.'
  if (!gate.desktop) return `${state} No account buttons are drawn: this session is not open in Claude Code's desktop app, so ${elsewhere}`
  if (!gate.here) return `${state} No account buttons are drawn: this session does not run on the computer in front of the person, so a link would open elsewhere; ${elsewhere}`
  const what = actsOf(facts).length === 1 ? 'checking again'
    : facts.signedIn ? 'connecting a Gmail or Outlook mailbox or a LinkedIn account to it and checking again' : 'signing it in and checking again'
  return `${state} The person's own buttons, ${what}, are under this call in Claude Code's desktop app. ${never}`
}

// --- One press ------------------------------------------------------------------------------------------------------

/** What a press came to: the line the strip says, the facts read again (null where none were), and the model's sentence. */
export type Performed = { readonly line: string | null; readonly facts: Facts | null; readonly tell: string | null }

/** The sentence the model is told after a sign-in Reply confirmed. */
export const signedInSentence = (profile: string): string => `Signed in to ${replyAccount(profile)}.`

/** The sentence the model is told after Check again: the state as it now reads, and never a link or a login. */
export const checkedSentence = (facts: Facts): string => {
  const total = facts.pending.length + facts.pendingMore
  const waiting = total === 0 ? 'no connection is waiting to be finished'
    : `${total} connection${total === 1 ? ' is' : 's are'} waiting to be finished`
  if (facts.program !== 'current' || facts.account === null) return `Checked Reply again: ${stateLine(facts)}`
  const state = facts.signedIn ? `signed in, and ${waiting}.` : accountState(facts, true)
  return `Checked ${replyAccount(facts.account)} again: ${state}`
}

/** The launch for an act, at or above the minimum (setup.ts:770-776), or the sentence it is refused with. */
async function actingLaunch(tools: Tools): Promise<Extract<Launch, { kind: 'found' }> | { kind: 'line'; line: string }> {
  const launch = await tools.find()
  if (launch.kind === 'missing') return { kind: 'line', line: notFoundSentence }
  if (launch.kind === 'refused') return { kind: 'line', line: launch.sentence }
  const said = await ran(tools, launch, ['--version'], versionLimitMs)
  // A program that could not be run, or did not answer its version in time, is said to be that, never "too old".
  if (said.exit === -1) return { kind: 'line', line: unrunSentence }
  const version = versionIn(said.stdout)
  if (version === null || !versionAtLeast(version, replyMinimumVersion)) return { kind: 'line', line: belowMinimumSentence(replyMinimumVersion) }
  return launch
}

type Step = { readonly line: string | null; readonly reread: boolean; readonly signIn?: true }

/** "Sign in with Reply" (setup.ts:1639-1648, `connectReply`): the program opens the browser itself. */
async function signIn(tools: Tools, account: string): Promise<Step> {
  const launch = await actingLaunch(tools)
  if (launch.kind === 'line') return { line: launch.line, reread: true }
  const result = await ran(tools, launch, asAccount(account, ['auth', 'login']), signInLimitMs)
  if (result.exit !== 0) return { line: words(result, sentences.signInFailed), reread: true }
  return { line: null, reread: true, signIn: true }
}

/**
 * "Add Gmail", "Add Outlook", "Add LinkedIn" (setup.ts:1522-1538, `replyConnect`): one connect, its link checked as
 * Desktop checks it and handed to the system's opener. The link stays in this function: it reaches no state, no line,
 * no log and no model.
 */
async function connect(tools: Tools, request: ConnectRequest, account: string): Promise<Step> {
  const launch = await actingLaunch(tools)
  if (launch.kind === 'line') return { line: launch.line, reread: true }
  const ending = endingOf(await ran(tools, launch, asAccount(account, connectArguments(request)), replyActLimitMs))
  if (ending.kind !== 'done') {
    const refusal = connectRefusal(ending)
    return { line: refusal.refused, reread: refusal.reread }
  }
  const link = readLink(ending.stdout)
  if (link === null) return { line: sentences.outcomeUnknown, reread: true }
  if (link.length > linkLimit || !isOpenableLink(link)) return { line: sentences.badLink, reread: true }
  let opened = false
  try {
    // The opener is handed the link as parsed, never as printed: the address the check read, with no quote in it.
    opened = await tools.open(new URL(link).href)
  } catch {
    opened = false
  }
  if (!opened) return { line: sentences.notOpened, reread: true }
  return { line: finishInBrowser, reread: false }
}

/** A press as the strip hands it: one of its buttons, Add LinkedIn with the name the person typed. */
export type Press = { readonly act: Exclude<Act, 'add-linkedin'> } | { readonly act: 'add-linkedin'; readonly name: string }

/**
 * One press, carried out: the act, the program read again where the act says so, and what the model is told. The
 * model is told only a sign-in Reply confirms and a Check again, in one plain sentence; an add is finished in the
 * browser, so it tells nothing until the person checks again. An act is made as `account`, the Reply account the row it
 * was pressed in names, never one the row does not show; with none named it runs nothing.
 */
export async function perform(tools: Tools, press: Press, account: string | null, campaign: string | null = null): Promise<Performed> {
  let step: Step
  try {
    if (press.act === 'check') step = { line: null, reread: true }
    else if (account === null) step = { line: ACCOUNT_UNREAD, reread: true }
    else if (press.act === 'sign-in') step = await signIn(tools, account)
    else if (press.act === 'add-gmail') step = await connect(tools, { channel: 'email', provider: 'gmail' }, account)
    else if (press.act === 'add-outlook') step = await connect(tools, { channel: 'email', provider: 'office365' }, account)
    else {
      const problem = linkedInNameProblem(press.name)
      if (problem !== null) return { line: problem, facts: null, tell: null }
      step = await connect(tools, { channel: 'linkedin', name: press.name.trim() }, account)
    }
  } catch {
    step = { line: sentences.unreached, reread: true }
  }
  let facts: Facts | null = null
  if (step.reread) {
    try {
      facts = await readFacts(tools, false, campaign)
    } catch {
      facts = null
    }
  }
  if (step.signIn === true && account !== null) {
    // Only a read of the same account, whose sign-in it read, says whether this one took. A read of another account,
    // or of none, says nothing of it: no line and nothing told, and the row draws that read as it is.
    const read = facts !== null && facts.account === account && !facts.notRead.includes('auth')
    const signedIn = read && facts.signedIn
    return { line: read && !signedIn ? sentences.signInFailed : null, facts, tell: signedIn ? signedInSentence(account) : null }
  }
  const tell = press.act === 'check' && facts !== null ? checkedSentence(facts) : null
  return { line: step.line, facts, tell }
}
