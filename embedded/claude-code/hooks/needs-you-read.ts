import type { NeedsYouApproval, NeedsYouQuestion, NeedsYouState } from '../types'

// The reads behind the Needs you card: the CLI's own JSON, through argv arrays and never a shell.
// Nothing here can decide anything: the only verbs on any argv are list and get.

type Run = (argv: readonly string[], init?: { timeoutMs?: number }) => Promise<{ exitCode: number; stdout: string; stderr: string }>

// Ten of each kind keeps the card short and the child processes few: one list, one get per item.
export const LIMIT = 10
const TIMEOUT_MS = 20_000

// The runtime's public ids are a prefix and ULID characters; fixtures use short ones. Anything
// else (a leading dash, a space, an @) never reaches argv.
const ID = /^(apr|dec)_[0-9A-Za-z]{1,40}$/
export const isId = (kind: 'apr' | 'dec', value: unknown): value is string =>
  typeof value === 'string' && ID.test(value) && value.startsWith(`${kind}_`)

export const UNAVAILABLE = {
  missing: 'Jason could not be run here: the jason command was not found or did not answer.',
  unreachable: 'Jason is not running, or this session may not talk to it.',
  refused: 'Jason refused to list what waits.',
  unreadable: 'Jason answered something this card cannot read.',
} as const

type Failure = { failed: keyof typeof UNAVAILABLE }
type Json = Record<string, unknown>

const isObject = (v: unknown): v is Json => typeof v === 'object' && v !== null && !Array.isArray(v)

const runJson = async (run: Run, argv: readonly string[]): Promise<Json | Failure> => {
  let r
  try {
    r = await run(argv, { timeoutMs: TIMEOUT_MS })
  } catch {
    return { failed: 'missing' }
  }
  if (r.exitCode === 3) return { failed: 'unreachable' }
  if (r.exitCode !== 0) return { failed: 'refused' }
  try {
    const parsed: unknown = JSON.parse(r.stdout)
    return isObject(parsed) ? parsed : { failed: 'unreadable' }
  } catch {
    return { failed: 'unreadable' }
  }
}

const failed = (v: Json | Failure): v is Failure => typeof (v as Failure).failed === 'string'

// Provider and person text is drawn and spoken, never obeyed: strip what could move a terminal
// (escapes, control and bidi characters) and bound the length.
const strip = (s: string): string =>
  s.replace(/[\u0000-\u0008\u000b-\u001f\u007f-\u009f‎‏‪-‮⁦-⁩]/g, '')
export const line = (v: unknown, max = 160): string | null => {
  if (typeof v !== 'string') return null
  const t = strip(v).replace(/\s+/g, ' ').trim()
  if (t === '') return null
  return t.length > max ? `${t.slice(0, max - 1)}…` : t
}

// Desktop's words for an operation (operationWords in its console); any other is shown as its code.
const WORDS: Record<string, string> = {
  'message.send': 'Message',
  'conversation.reply': 'Reply',
  'social_invitation.send': 'LinkedIn invite',
  'campaign.activate': 'Start sequence',
  'campaign.enroll': 'Add to sequence',
  'enrollment.stop': 'Stop sequence',
  'audience.search': 'Find people',
}
export const operationWords = (op: string): string => WORDS[op] ?? line(op, 60) ?? 'Approval'

const get = (o: unknown, ...path: string[]): unknown => {
  let cur = o
  for (const k of path) {
    if (!isObject(cur)) return undefined
    cur = cur[k]
  }
  return cur
}

// The letter's first lines: the subject, then the first lines of the body. Where an operation has
// no letter, the runtime's own one-line summary.
const approvalLines = (full: Json | null): string[] => {
  if (full === null) return []
  const message = get(full, 'subject', 'input', 'args', 'message')
  const out: string[] = []
  const subject = line(get(message, 'subject'), 120)
  if (subject !== null) out.push(`Subject: ${subject}`)
  const body = get(message, 'body')
  if (typeof body === 'string') {
    for (const raw of strip(body).split('\n')) {
      const l = line(raw, 160)
      if (l !== null) out.push(l)
      if (out.length >= 4) break
    }
  }
  if (out.length > 0) return out
  const summary = line(get(full, 'preview', 'summary'), 240)
  return summary === null ? [] : [summary]
}

const toApproval = (item: Json, full: Json | null): NeedsYouApproval | null => {
  if (!isId('apr', item.id)) return null
  const to =
    line(item.contact_name, 80) ??
    line(get(full, 'preview', 'highlights', '/contacts/0/channels/0/value'), 120) ??
    line(get(full, 'preview', 'contact', 'value'), 120)
  return {
    id: item.id,
    what: operationWords(typeof item.operation === 'string' ? item.operation : ''),
    to,
    campaign: line(item.campaign_name, 80),
    lines: approvalLines(full),
  }
}

const toQuestion = (item: Json, full: Json | null): NeedsYouQuestion | null => {
  if (!isId('dec', item.id)) return null
  const question = line(item.question, 300)
  if (question === null) return null
  const raw = get(full, 'options')
  const options: NeedsYouQuestion['options'] = []
  if (Array.isArray(raw)) {
    for (const o of raw.slice(0, 8)) {
      const label = line(get(o, 'label'), 80)
      if (label !== null) options.push({ label, detail: line(get(o, 'detail'), 160) })
    }
  }
  return { id: item.id, question, campaign: line(item.campaign_name, 80), to: line(item.contact_name, 80), options }
}

// One list and one get per item, in parallel. A get that fails costs that item its detail, not the card.
const readKind = async <T extends object>(
  run: Run,
  noun: 'approval' | 'decision',
  build: (item: Json, full: Json | null) => T | null,
): Promise<{ items: T[]; hasMore: boolean } | Failure> => {
  const listed = await runJson(run, ['jason', noun, 'list', '--status', 'pending', '--limit', String(LIMIT)])
  if (failed(listed)) return listed
  if (!Array.isArray(listed.items)) return { failed: 'unreadable' }
  const rows = listed.items.filter(isObject).slice(0, LIMIT)
  const kind = noun === 'approval' ? 'apr' : 'dec'
  const items = await Promise.all(
    rows.map(async (row): Promise<T | null> => {
      if (!isId(kind, row.id)) return null
      const full = await runJson(run, ['jason', noun, 'get', row.id])
      return build(row, failed(full) ? null : full)
    }),
  )
  return {
    items: items.flatMap(i => (i === null ? [] : [i])),
    hasMore: typeof listed.next_cursor === 'string' && listed.next_cursor !== '',
  }
}

export const readWaiting = async (run: Run): Promise<NeedsYouState> => {
  const [a, d] = await Promise.all([
    readKind(run, 'approval', toApproval),
    readKind(run, 'decision', toQuestion),
  ])
  // Jason absent or unreachable is said before a refusal or an unreadable answer.
  const fails = [a, d].filter(failed).map(f => f.failed)
  if (fails.length > 0) {
    const first = (['missing', 'unreachable', 'refused', 'unreadable'] as const).find(k => fails.includes(k))
    return { status: 'unavailable', line: UNAVAILABLE[first ?? 'unreadable'] }
  }
  if (failed(a) || failed(d)) return { status: 'unavailable', line: UNAVAILABLE.unreadable }
  return { status: 'ok', approvals: a.items, questions: d.items, hasMore: a.hasMore || d.hasMore }
}

export const countOf = (s: Extract<NeedsYouState, { status: 'ok' }>): string =>
  `${s.approvals.length + s.questions.length}${s.hasMore ? '+' : ''}`

// The same facts as text for the model: ids, kinds, whom, which campaign, a question's options. The
// letter's own words are left out on purpose: they are the card's, and the model need not read them.
export const textOf = (s: NeedsYouState): string => {
  if (s.status === 'unavailable') return `${s.line} Nothing could be read, so nothing is known to wait.`
  if (s.approvals.length + s.questions.length === 0) return 'Nothing is waiting for your decision.'
  const out = [`${countOf(s)} item(s) wait on the person${s.hasMore ? ' (more wait than are listed)' : ''}.`]
  for (const a of s.approvals) {
    out.push(`- [${a.id}] approval: ${a.what}${a.to ? ` to ${a.to}` : ''}${a.campaign ? `, campaign ${a.campaign}` : ''}`)
  }
  for (const q of s.questions) {
    const opts = q.options.length > 0 ? `; options: ${q.options.map(o => o.label).join(' / ')}` : '; answered in words'
    out.push(`- [${q.id}] question: ${q.question}${q.campaign ? ` (campaign ${q.campaign})` : ''}${opts}`)
  }
  out.push('The person decides with the buttons on the card; you do not decide these.')
  return out.join('\n')
}
