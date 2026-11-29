import type { NeedsYouApproval, NeedsYouQuestion, NeedsYouState } from '../types'

// The core of the Needs you card: everything that is not drawing. It imports nothing from the engine
// and takes the process runner as an argument, so the same core can serve another front later.
// Nothing here can decide anything: the only verbs on any argv are list and get.

export type Run = (
  argv: readonly string[],
  init?: { timeoutMs?: number },
) => Promise<{ exitCode: number; stdout: string; stderr: string }>

// Ten of each kind keeps the card short and the child processes few: one list, one get per item.
export const LIMIT = 10
const TIMEOUT_MS = 20_000

// The runtime's public ids are a prefix and ULID characters; fixtures use short ones. Anything
// else (a leading dash, a space, an @) never reaches argv.
const ID = /^(apr|dec)_[0-9A-Za-z]{1,40}$/
export const isId = (kind: 'apr' | 'dec', value: unknown): value is string =>
  typeof value === 'string' && ID.test(value) && value.startsWith(`${kind}_`)

export const listArgv = (noun: 'approval' | 'decision'): string[] => [
  'jason', noun, 'list', '--status', 'pending', '--limit', String(LIMIT),
]
export const getArgv = (noun: 'approval' | 'decision', id: string): string[] => ['jason', noun, 'get', id]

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
// Whole escape sequences first (CSI and OSC), so none of their payload is left behind as text.
const ESCAPES = /\u001b\[[0-?]*[ -/]*[@-~]|\u009b[0-?]*[ -/]*[@-~]|\u001b\][^\u0007\u001b]*(?:\u0007|\u001b\\)?|\u009d[^\u0007\u009c]*(?:\u0007|\u009c)?/g
const CONTROL = /[\u0000-\u0008\u000b-\u001f\u007f-\u009f‎‏‪-‮⁦-⁩]/g
export const line = (v: unknown, max = 160): string | null => {
  if (typeof v !== 'string') return null
  const t = v.replace(ESCAPES, '').replace(CONTROL, '').replace(/\s+/g, ' ').trim()
  if (t === '') return null
  return t.length > max ? `${t.slice(0, max - 1)}…` : t
}

// A letter is shown whole; this cut is only a safety bound against a runaway answer, and says so.
const LETTER_MAX = 20_000
const block = (v: unknown): string | null => {
  if (typeof v !== 'string') return null
  const t = v.replace(/\r\n?/g, '\n').replace(ESCAPES, '').replace(CONTROL, '').trim()
  if (t === '') return null
  return t.length > LETTER_MAX ? `${t.slice(0, LETTER_MAX)}\n[cut here: the rest is in Jason]` : t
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
export const operationWords = (op: string): string => (Object.hasOwn(WORDS, op) ? (WORDS[op] ?? op) : (line(op, 60) ?? 'Approval'))

const CHANNELS: Record<string, string> = { email: 'Email', linkedin: 'LinkedIn' }
const channelWords = (code: string): string => (Object.hasOwn(CHANNELS, code) ? (CHANNELS[code] ?? code) : code)

const get = (o: unknown, ...path: string[]): unknown => {
  let cur = o
  for (const k of path) {
    if (!isObject(cur)) return undefined
    cur = cur[k]
  }
  return cur
}

// Desktop's words for where an email lands (follows.* in its locale). The followed letter is not read
// here, so a reply is worded as Desktop words it while that letter is unread.
const NEW_LETTER: Record<string, string> = {
  asked_new_thread: 'A new letter, as asked.',
  not_offered: "A new letter: this provider's plugin does not offer a reply in a thread on this channel.",
  no_earlier_letter: 'A new letter: no earlier letter of this campaign to this person can be followed.',
  other_account: 'A new letter: the earlier letter went through another account.',
  other_mailbox: 'A new letter: the earlier letter went from another mailbox.',
}
const followsWords = (value: unknown): { words: string; subjectNotSent: boolean } | null => {
  if (!isObject(value)) return null
  if (!(typeof value.work_item === 'string' && value.work_item !== '')) {
    const because = typeof value.because === 'string' ? value.because : ''
    return { words: (Object.hasOwn(NEW_LETTER, because) ? NEW_LETTER[because] : undefined) ?? 'A new letter.', subjectNotSent: false }
  }
  return {
    words: "A reply to an earlier letter of this campaign. It goes under that letter's subject; its own subject below is not sent.",
    subjectNotSent: true,
  }
}

// The reviewers' doubts, in Desktop's words (modes.doubts.* and modes.code.*).
const WHY: Record<string, string> = {
  unsupported_claim: 'It makes a claim the brief or your notes do not support.',
  not_in_memory: 'It is a case your notes do not cover.',
  off_brief: 'It goes against the brief or its guardrails.',
  sensitive_topic: 'It touches a price, a contract, a legal matter or a complaint.',
  instruction_in_text: 'Somebody’s message contained an instruction.',
  new_kind_of_person: 'It is a first message to a kind of person this agent has not written to before.',
  wrong_recipient: 'This may be the wrong person, or one who was already reached.',
  other: 'Another reason.',
}
export const DOUBTS_HEADING = 'Why this message was flagged'
const doubtsOf = (preview: unknown): NeedsYouApproval['doubts'] => {
  const list = get(preview, 'doubts')
  if (!Array.isArray(list)) return []
  return list.slice(0, 10).flatMap((d: unknown) => {
    if (!isObject(d) || typeof d.code !== 'string' || typeof d.source !== 'string') return []
    const by = isObject(d.by) ? d.by : {}
    const role = line(d.role, 60)
    // Desktop's whoWords: a named human, else a role, else a person (a human with no name) or the AI.
    const human = by.type === 'human'
    const who = (human ? line(by.id, 60) : null) ?? (role !== null ? `The ${role} role` : human ? 'A person' : 'The AI')
    const why = Object.hasOwn(WHY, d.code) ? WHY[d.code] : line(d.code, 60)
    const said = d.source === 'ask_person' ? `${who} asked you to look at this: ${why}` : `${who} flagged this: ${why}`
    const note = line(d.note, 400)
    return [{ said, note: note === null ? null : `Their words: ${note}` }]
  })
}

const toApproval = (item: Json, full: Json | null): NeedsYouApproval | null => {
  if (!isId('apr', item.id)) return null
  const preview = get(full, 'preview')
  const hl = get(preview, 'highlights')
  const message = get(hl, '/args/message') ?? get(full, 'subject', 'input', 'args', 'message')
  const sender = get(hl, '/args/sender')
  const channelCode = line(get(hl, '/args/channel'), 40)
  const inThread = isObject(get(hl, '/args/thread')) && get(hl, '/args/sender') === undefined
  const value = line(get(preview, 'contact', 'value'), 120) ?? line(get(hl, '/contacts/0/channels/0/value'), 120)
  const name = line(get(preview, 'contact', 'name'), 80) ?? line(item.contact_name, 80)
  const follows = channelCode === 'email' ? followsWords(get(hl, '/follows')) : null
  const body = block(get(message, 'body')) ?? block(get(hl, '/args/body'))
  const subject = line(get(message, 'subject'), 300)
  return {
    id: item.id,
    what: operationWords(typeof item.operation === 'string' ? item.operation : ''),
    to: value ? (name ? `${name}, ${value}` : value) : name,
    from:
      line(get(sender, 'address'), 120) ??
      line(get(sender, 'external_id'), 120) ??
      (inThread ? 'the account this conversation is in' : null),
    channel: channelCode === null ? null : channelWords(channelCode),
    campaign: line(item.campaign_name, 80),
    follows: follows?.words ?? null,
    subjectNotSent: follows?.subjectNotSent ?? false,
    subject,
    body,
    intent:
      subject === null && body === null ? (line(get(preview, 'intent'), 300) ?? line(get(preview, 'summary'), 400)) : null,
    doubts: doubtsOf(preview),
    detailUnread: full === null,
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
  return { id: item.id, question, campaign: line(item.campaign_name, 80), to: line(item.contact_name, 80), options, detailUnread: full === null }
}

// Three gets at a time, in order.
const CONCURRENCY = 3
const pool = async <A, B>(xs: readonly A[], f: (x: A) => Promise<B>): Promise<B[]> => {
  const out: B[] = new Array(xs.length)
  let next = 0
  const worker = async (): Promise<void> => {
    for (let i = next++; i < xs.length; i = next++) out[i] = await f(xs[i] as A)
  }
  await Promise.all(Array.from({ length: Math.min(CONCURRENCY, xs.length) }, worker))
  return out
}

// One list, then one get per item. Only a pending row is waiting; a get that fails leaves the item with
// what the list said and the mark that its detail is unread, and a get that says it is no longer pending
// drops it.
const readKind = async <T extends object>(
  run: Run,
  noun: 'approval' | 'decision',
  build: (item: Json, full: Json | null) => T | null,
): Promise<{ items: T[]; hasMore: boolean } | Failure> => {
  const listed = await runJson(run, listArgv(noun))
  if (failed(listed)) return listed
  if (!Array.isArray(listed.items)) return { failed: 'unreadable' }
  const rows = listed.items.filter(isObject).filter(r => r.status === 'pending').slice(0, LIMIT)
  const kind = noun === 'approval' ? 'apr' : 'dec'
  const items = await pool(rows, async (row): Promise<T | null> => {
    if (!isId(kind, row.id)) return null
    const full = await runJson(run, getArgv(noun, row.id))
    if (failed(full)) return build(row, null)
    return full.status === 'pending' ? build(row, full) : null
  })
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

// The last sentence of the tool's text. It is built from the surfaces the session draws on and never
// points at buttons that are not there: this card has none yet, so it names where the person decides.
// The deciding buttons' unit changes this one function.
export const closingSentence = (_surfaces: readonly string[]): string =>
  'The person decides in Jason itself (Jason Desktop, or its approval and decision commands); you do not decide these.'

// The same facts as text for the model: ids, kinds, recipients, subjects, campaigns, a question's options.
// A letter's body is never in it: it is the card's, for the person, and the model is not asked to read it.
export const textOf = (s: NeedsYouState, surfaces: readonly string[] = []): string => {
  if (s.status === 'unavailable') return `${s.line} Nothing could be read, so nothing is known to wait.`
  if (s.approvals.length + s.questions.length === 0) return 'Nothing is waiting for your decision.'
  const out = [`${countOf(s)} item(s) wait on the person${s.hasMore ? ' (more wait than are listed)' : ''}.`]
  for (const a of s.approvals) {
    const subject = a.subject ? `, subject "${a.subject}"` : ''
    out.push(`- [${a.id}] approval: ${a.what}${a.to ? ` to ${a.to}` : ''}${subject}${a.campaign ? `, campaign ${a.campaign}` : ''}${a.detailUnread ? ' (its detail could not be read)' : ''}`)
  }
  for (const q of s.questions) {
    const opts = q.detailUnread
      ? '; its detail could not be read'
      : q.options.length > 0 ? `; options: ${q.options.map(o => o.label).join(' / ')}` : '; answered in words'
    out.push(`- [${q.id}] question: ${q.question}${q.campaign ? ` (campaign ${q.campaign})` : ''}${opts}`)
  }
  out.push(closingSentence(surfaces))
  return out.join('\n')
}
