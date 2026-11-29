import type { StartAccount, StartChannel, StartFacts, StartPending } from '../types'

// Pure: how Jason Desktop reads the Reply CLI and what its Reply card says, copied so this card says the same. Each
// block names the file of `desktop/src` or `ui/src/console` it was copied from; a change there is a change here.

/** setup-model.ts:407: the oldest Reply CLI the Reply card's acts use. */
export const replyMinimumVersion = '0.23.0'
/** setup.ts:305: how long a browser sign-in may take. */
export const signInLimitMs = 5 * 60_000
/** reply-accounts.ts:15: how long one account verb may take. */
export const replyActLimitMs = 30_000
/** setup.ts:502: how long `reply --version` may take. */
export const versionLimitMs = 15_000

/** setup-model.ts:410: read one at a time, in the order the card shows them. */
export const replyChannels: readonly StartChannel[] = ['email', 'linkedin']

/** setup-model.ts:386-399. */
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

/** What one run of a program came to; exit -1 when it could not be started or was stopped at its limit. */
export type RunResult = { exit: number; stdout: string; stderr: string }

const profileLimit = 64

/** setup-model.ts:438-446: `reply auth status --json`. */
export function parseReplyAuth(stdout: string): { signedIn: boolean; user: string | null; profile: string | null } {
  try {
    const raw = JSON.parse(stdout) as { authenticated?: unknown; profile?: unknown; user?: { username?: unknown } }
    const profile = typeof raw.profile === 'string' && raw.profile.length > 0 && raw.profile.length <= profileLimit ? raw.profile : null
    return { signedIn: raw.authenticated === true, user: typeof raw.user?.username === 'string' ? raw.user.username : null, profile }
  } catch {
    return { signedIn: false, user: null, profile: null }
  }
}

/** setup-model.ts:462-475: `reply account list --channel <channel> --json`, Reply's `reply_status` as the state. */
function parseReplyAccounts(stdout: string): StartAccount[] {
  try {
    const raw = JSON.parse(stdout) as { items?: Record<string, unknown>[] }
    return (raw.items ?? []).map(item => ({
      channel: String(item['channel'] ?? ''),
      name: String(item['name'] ?? ''),
      address: String(item['address'] ?? ''),
      status: typeof item['reply_status'] === 'string' ? item['reply_status'] : '',
    }))
  } catch {
    return []
  }
}

/** setup-model.ts:487: the CLI's code for a channel the account's plan or role does not include. */
const channelAbsentCode = 'access.feature_unavailable'

export type ReplyChannelRead = { kind: 'listed'; accounts: StartAccount[] } | { kind: 'absent' } | { kind: 'unread' }

/** setup-model.ts:494-511. */
export function readReplyChannel(result: RunResult): ReplyChannelRead {
  if (result.exit === 0) {
    try {
      const raw = JSON.parse(result.stdout) as { items?: unknown }
      return Array.isArray(raw.items) ? { kind: 'listed', accounts: parseReplyAccounts(result.stdout) } : { kind: 'unread' }
    } catch {
      return { kind: 'unread' }
    }
  }
  if (result.exit !== 1) return { kind: 'unread' }
  const last = result.stderr.split(/\r?\n/).map(line => line.trim()).filter(line => line !== '').pop()
  try {
    const code = (JSON.parse(last ?? '') as { error?: { code?: unknown } }).error?.code
    return code === channelAbsentCode ? { kind: 'absent' } : { kind: 'unread' }
  } catch {
    return { kind: 'unread' }
  }
}

// ---- reply-cli-account.ts: the account verbs' arguments, prints and codes --------------------------------------------

export type ReplyProvider = 'gmail' | 'office365'

/** reply-cli-account.ts:42-45: the name is one argument with its flag, so no name can be read as another option. */
export function connectArguments(request: { channel: 'linkedin'; name: string } | { channel: 'email'; provider: ReplyProvider }): string[] {
  if (request.channel === 'linkedin') return ['account', 'connect', '--channel', 'linkedin', `--name=${request.name}`, '--json']
  return ['account', 'connect', '--channel', 'email', '--provider', request.provider, '--json']
}

/** reply-cli-account.ts:53. */
export const pendingArguments = (channel: StartChannel): string[] => ['account', 'pending', '--channel', channel, '--json']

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

export type ReplyCliEnding = { kind: 'done'; stdout: string } | { kind: 'refused'; code: string | null } | { kind: 'unknown' } | { kind: 'unreached' }

const codeShape = /^[a-z][a-z0-9_]*(?:\.[a-z0-9_]+)*$/

/** reply-cli-account.ts:82-93: how a verb ended, read from its exit code and its own print, never from its words. */
export function replyCliEnding(result: RunResult): ReplyCliEnding {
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
export function readLink(stdout: string): { channel: StartChannel; link: string } | null {
  const raw = objectOf(stdout)
  if (raw === null) return null
  const { channel, link, kind } = raw
  if ((channel !== 'email' && channel !== 'linkedin') || typeof link !== 'string' || link === '') return null
  if ((kind !== 'connect' && kind !== 'reconnect') || raw['link_kind'] !== 'connection_link') return null
  return { channel, link }
}

/** reply-cli-account.ts:143-164: `account pending`, which never prints a link. */
export function readPending(stdout: string): StartPending[] | null {
  const items = objectOf(stdout)?.['items']
  if (!Array.isArray(items)) return null
  const rows: StartPending[] = []
  for (const item of items) {
    if (typeof item !== 'object' || item === null) continue
    const row = item as Record<string, unknown>
    const channel = row['channel']
    if (positive(row['id']) === null || (channel !== 'email' && channel !== 'linkedin')) continue
    const kind = row['kind']
    rows.push({
      channel,
      name: text(row['name']) ?? '',
      kind: kind === 'connect' || kind === 'reconnect' ? kind : null,
      expiresAt: text(row['expires_at']),
      expired: row['expired'] === true,
    })
  }
  return rows
}

// ---- reply-accounts.ts: Desktop's sentences, its refusals and its link check -----------------------------------------

/** reply-accounts.ts:28-52, the ones this card's acts can end with. "The desktop" names itself there; here, Jason. */
export const replySentences = {
  badName: 'Name the LinkedIn account in one line of up to 100 characters.',
  busy: 'Another act on a Reply account is going; wait for it.',
  signedOut: 'The LinkedIn account is signed out of LinkedIn, so Reply did not do it: reconnect the account first.',
  outcomeUnknown: 'Reply did not say how that ended; the list is read again to show where it stands.',
  stateChanged: 'The account’s state changed meanwhile, so nothing was changed; the list is read again.',
  stateUnknown: 'Reply gave the account a state Jason does not know, so nothing was changed; the list is read again.',
  pauseUnavailable: 'Reply cannot pause this account from the status it is in.',
  accountGone: 'Reply no longer has that account; the list is read again.',
  mailboxLimit: 'This Reply account has reached the number of mailboxes its plan allows.',
  mailboxSeat: 'One more mailbox would need another paid seat in Reply.',
  linkedInLimit: 'This Reply account has reached the number of LinkedIn accounts its plan allows.',
  notInPlan: 'This Reply account’s plan or role does not include that.',
  unreached: 'The Reply CLI did not answer in time, or could not be run; try again.',
  unreachedWrite: 'The Reply CLI did not answer in time, or could not be run; the list is read again to show whether it was done.',
  badLink: 'The Reply CLI answered a link Jason does not open; the list is read again.',
  notOpened: 'The browser could not be asked to open the link; the list is read again.',
} as const

/** reply-accounts.ts:55-56. */
const otherRefusal = (code: string | null): string =>
  code === null ? 'Reply did not do it, and the Reply CLI gave no code.' : `Reply did not do it: the Reply CLI answered ${code}.`

/** reply-accounts.ts:59-60. */
export const belowMinimumSentence = (minimum: string): string =>
  `Managing Reply accounts here needs the Reply CLI ${minimum} or later: update the Reply CLI.`

/** reply-accounts.ts:62-71: one plain line of one to a hundred characters, trimmed. */
export function linkedInNameProblem(value: unknown): string | null {
  if (typeof value !== 'string') return replySentences.badName
  const name = value.trim()
  const length = [...name].length
  if (length === 0 || length > 100 || /[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/u.test(name)) return replySentences.badName
  return null
}

/** An act that ended without its effect: the sentence, and whether the card reads the list again. */
export type ReplyRefusal = { refused: string; reread: boolean }

const planLimits: Readonly<Record<string, string>> = {
  [codes.emailAccountLimitReached]: replySentences.mailboxLimit,
  [codes.emailAccountNoFreeMailboxSlots]: replySentences.mailboxSeat,
  [codes.linkedInAccountLimitReached]: replySentences.linkedInLimit,
  [codes.accessFeatureUnavailable]: replySentences.notInPlan,
}

const rereads: Readonly<Record<string, string>> = {
  [codes.outcomeUnknown]: replySentences.outcomeUnknown,
  [codes.accountStatusChanged]: replySentences.stateChanged,
  [codes.accountStatusUnknown]: replySentences.stateUnknown,
  [codes.accountPauseUnavailable]: replySentences.pauseUnavailable,
  [codes.emailAccountNotFound]: replySentences.accountGone,
  [codes.linkedInAccountNotFound]: replySentences.accountGone,
}

/** reply-accounts.ts:117-135, for `connect`, the one verb this card runs: a write. */
export function connectRefusal(ending: Exclude<ReplyCliEnding, { kind: 'done' }>): ReplyRefusal {
  if (ending.kind === 'unknown') return { refused: replySentences.outcomeUnknown, reread: true }
  if (ending.kind === 'unreached') return { refused: replySentences.unreachedWrite, reread: true }
  const code = ending.code
  if (code === null) return { refused: otherRefusal(null), reread: false }
  if (code === codes.linkedInInvalidCookie) return { refused: replySentences.signedOut, reread: false }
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

/** setup.ts:365-367: a program's own words, else the sentence. */
export function words(result: RunResult, otherwise: string): string {
  return (result.stderr.trim() || result.stdout.trim() || otherwise).slice(-1000)
}

// ---- ui/src/console/connect.ts: what the Reply card shows ------------------------------------------------------------

/** connect.ts:64-67. */
export const channelHeadings: Readonly<Record<StartChannel, string>> = { email: 'Email', linkedin: 'LinkedIn' }

export type Tone = 'green' | 'amber' | 'red' | 'gray'

/** connect.ts:77-89: Reply's state for an account, in words, by channel. */
const states: Record<string, Record<string, readonly [string, Tone]>> = {
  email: {
    connected: ['Connected', 'green'],
    disconnected: ['Disconnected', 'red'],
    unknown: ['Unknown', 'gray'],
  },
  linkedin: {
    enabled: ['Enabled', 'green'],
    disabled: ['Disabled', 'gray'],
    cookieInvalid: ['Signed out', 'red'],
    dailyLimitReached: ['Daily limit reached', 'amber'],
  },
}

/** connect.ts:92-95: text the card did not write, cut to forty characters. */
export const cap = (value: string): string => {
  const characters = [...value]
  return characters.length > 40 ? `${characters.slice(0, 40).join('')}…` : value
}

/** connect.ts:107-111: a word not known is shown as Reply wrote it. */
export function stateOf(account: StartAccount): readonly [string, Tone] {
  if (!account.status) return ['State unknown', 'gray']
  const known = Object.hasOwn(states, account.channel) ? states[account.channel]! : {}
  return Object.hasOwn(known, account.status) ? known[account.status]! : [cap(account.status), 'gray']
}

/** connect.ts:100-106: one line for each channel that was not listed. */
export function unlistedLines(facts: StartFacts): string[] {
  return [
    ...facts.absent.map(channel => `This Reply account has no ${channel === 'linkedin' ? 'LinkedIn' : 'email'}.`),
    ...facts.unread.map(channel => `${channel === 'linkedin' ? 'LinkedIn' : 'Email'} accounts could not be read. Check again.`),
  ]
}

/** connect.ts:443-447: `2026-11-19 04:59 UTC`; null for one that is not a moment. */
function momentOf(value: string | null): string | null {
  if (value === null) return null
  const at = new Date(/(?:Z|[+-]\d{2}:\d{2})$/.test(value) ? value : `${value}Z`)
  return Number.isNaN(at.getTime()) ? null : `${at.toISOString().slice(0, 16).replace('T', ' ')} UTC`
}

/** connect.ts:585-595: a link made and not used yet, its name, its state and its pill. */
export function pendingWords(row: StartPending): { name: string; state: string; pill: string } {
  const until = momentOf(row.expiresAt)
  return {
    name: cap(row.name || (row.kind === 'reconnect' ? 'A reconnect' : 'A new account')),
    state: row.expired ? 'Its link expired' : until ? `Link valid until ${until}` : 'Waiting to be finished',
    pill: row.expired ? 'Expired' : 'Waiting',
  }
}

/** connect.ts:1086. */
export const pendingHint = 'A link here is not shown again: add the account again to make a new link.'

/** connect.ts:995-1007: a CLI that is not found. */
export const notFoundSentence = 'The Reply CLI was not found.'

/** setup-model.ts:382: how the Reply CLI is installed. */
export const replyInstallCommand = 'npm install -g reply-cli'

// ---- This card's own ----------------------------------------------------------------------------------------------

/** What the person does once a link opened in their browser. */
export const finishInBrowser = 'Finish in your browser, then Check again.'

/** The prompt the agent is handed after a sign-in, under the plugin's name. */
export const signedInPrompt = 'Signed in to Reply.'

/** What the model may pass: the campaign and the plan's words, all optional, each kept only when it is text. */
export type StartInput = { campaignId?: string; goal?: string; audience?: string; style?: string }

export function startInputOf(input: unknown): StartInput {
  const raw = typeof input === 'object' && input !== null ? (input as Record<string, unknown>) : {}
  const out: StartInput = {}
  const take = (field: string): string | undefined => {
    const value = raw[field]
    return typeof value === 'string' && value.trim() !== '' ? value : undefined
  }
  const campaignId = take('campaign_id')
  const goal = take('goal')
  const audience = take('audience')
  const style = take('style')
  if (campaignId !== undefined) out.campaignId = campaignId
  if (goal !== undefined) out.goal = goal
  if (audience !== undefined) out.audience = audience
  if (style !== undefined) out.style = style
  return out
}

/** Whether a channel's add buttons are offered: signed in with a current CLI, and the channel in the plan. */
export const offersAdding = (facts: StartFacts, channel: StartChannel): boolean =>
  facts.signedIn && facts.cli === 'current' && !facts.absent.includes(channel)

/** The facts as text for the model: the same facts the card draws, and whose steps the buttons are. */
export function factsText(facts: StartFacts): string {
  const lines: string[] = []
  if (facts.cli === 'missing') {
    lines.push(`The Reply CLI is not installed. Install it with \`${replyInstallCommand}\` (it needs Node.js and npm), then call this tool again.`)
  } else if (facts.cli === 'refused') {
    lines.push(`The Reply CLI was found and not started: ${facts.cliLine ?? ''}`)
  } else if (facts.cli === 'below') {
    lines.push(`The Reply CLI ${facts.version ?? '(its version could not be read)'} is older than ${replyMinimumVersion}, the oldest Jason uses. Update it with \`${replyInstallCommand}\`, then call this tool again.`)
  } else {
    lines.push(`The Reply CLI ${facts.version ?? ''} is installed.`)
  }
  if (facts.cli === 'current' || facts.cli === 'below') {
    lines.push(facts.signedIn
      ? `Reply: signed in as ${facts.user ?? 'a user Reply did not name'}${facts.profile === null ? '' : ` (profile ${facts.profile})`}.`
      : 'Reply: not signed in.')
  }
  if (facts.signedIn && facts.cli === 'current') {
    const missing: string[] = []
    for (const channel of replyChannels) {
      const heading = channelHeadings[channel]
      if (facts.absent.includes(channel)) {
        lines.push(`${heading}: this Reply account's plan or role does not include it.`)
        continue
      }
      if (facts.unread.includes(channel)) {
        lines.push(`${heading}: the accounts could not be read.`)
        continue
      }
      const accounts = facts.accounts.filter(each => each.channel === channel)
      if (accounts.length === 0) missing.push(channel === 'email' ? 'a mailbox' : 'a LinkedIn account')
      lines.push(accounts.length === 0
        ? `${heading}: no account connected.`
        : `${heading}: ${accounts.map(each => `${each.name} <${each.address}> (${stateOf(each)[0]})`).join('; ')}.`)
      const waiting = facts.pending.filter(each => each.channel === channel)
      if (waiting.length > 0) {
        lines.push(`${heading} links made and not used yet: ${waiting.map(each => { const w = pendingWords(each); return `${w.name} (${w.pill.toLowerCase()})` }).join('; ')}.`)
      }
    }
    if (missing.length > 0) lines.push(`Missing: ${missing.join(' and ')}.`)
  }
  lines.push('The person\'s own steps, signing in to Reply and adding a Gmail, Outlook or LinkedIn account, are buttons on the card under this call: ask them to press one, and do not run those steps yourself.')
  return lines.join('\n')
}
