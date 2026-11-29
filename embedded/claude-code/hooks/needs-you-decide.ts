import type { ProcessRunInit, ProcessRunResult, RenderSurface, SessionInfo } from 'claude-code'

// How the Needs you card decides: the one place a person's press becomes a deciding command. Nothing here is reached
// from the tool the model calls; the card's Button handlers alone call `pressApproval` and `pressDecision`.

/** What of `$` deciding reaches: the commands it runs, the environment it reads and where the session draws. */
export type Reach = {
  readonly process: { run: (argv: readonly string[], init?: ProcessRunInit) => Promise<ProcessRunResult> }
  readonly env: { get: (name: string) => Promise<string | undefined> }
  readonly session: {
    info: () => Promise<Pick<SessionInfo, 'platform'>>
    surfaces: () => Promise<readonly RenderSurface[]>
  }
}

/** A JSON value as the CLI prints it. */
export type Json = null | boolean | number | string | readonly Json[] | { readonly [key: string]: Json }
/** An approval or a question as `jason approval get` or `jason decision get` prints it, whole. */
export type Item = { readonly [key: string]: Json }

// --- Who presses -----------------------------------------------------------------------------------------------

/** The longest account name the actor carries: the runtime's limit on an actor's id, as Jason Desktop holds it. */
export const accountLimit = 100

const nameCharacters = /^[\p{L}\p{N}._ -]+$/u

/**
 * Whether the system's account name can stand after `human:` exactly as the system gives it: the rule Jason Desktop
 * names the person by (`desktop/src/chat-header.ts`, `usableAccount`). A name outside it is never changed to fit.
 */
export function usableAccount(account: unknown): account is string {
  return typeof account === 'string' && account.length > 0 && account.length <= accountLimit
    && account.trim() === account && nameCharacters.test(account)
}

/**
 * The account the session runs as, `USERNAME` on Windows and `USER` elsewhere, or null when it cannot stand as an
 * actor. A label, as every actor in Jason is: other code in the session can set the environment.
 */
export async function accountOf($: Reach): Promise<string | null> {
  const { platform } = await $.session.info()
  const name = platform === 'windows' ? await $.env.get('USERNAME') : await $.env.get('USER')
  return usableAccount(name) ? name : null
}

/**
 * Whether the session is one of Jason's own runs or a Desktop chat turn, where nothing of the plugin may decide: the
 * runtime refuses a person's verb from a run, and a role's run is no place for a person's buttons.
 */
export async function isLaunchedRun($: Reach): Promise<boolean> {
  const marks = [
    await $.env.get('JASON_ATTEMPT_ID'),
    await $.env.get('JASON_CONFINED'),
    await $.env.get('JASON_CHAT_TURN'),
  ]
  return marks.some(mark => mark !== undefined)
}

/** The surfaces a person decides on with the card's buttons; every other surface is told to decide in words. */
export const decidingSurfaces: readonly RenderSurface[] = ['desktop', 'terminal']

/**
 * The actor's account when the card may draw deciding buttons on this surface, else null: only on Desktop and the
 * terminal, never in a launched run, and never without a usable account name.
 */
export async function decidingAccount($: Reach, surface: RenderSurface): Promise<string | null> {
  if (!decidingSurfaces.includes(surface)) return null
  if (await isLaunchedRun($)) return null
  return accountOf($)
}

/** What the card says in place of its buttons, where it draws none. */
export const IN_WORDS = 'Decide these in words in the conversation: this card has no buttons here.'

/**
 * The last sentence of the tool's answer to the model, built from the surfaces attached now, so it never points at
 * buttons that are not drawn. The model decides nothing either way.
 */
export async function closingSentence($: Reach): Promise<string> {
  const attached = await $.session.surfaces()
  const deciding = attached.filter(surface => decidingSurfaces.includes(surface))
  const others = attached.filter(surface => !decidingSurfaces.includes(surface))
  const able = deciding.length > 0 && !(await isLaunchedRun($)) && (await accountOf($)) !== null
  const never = 'You decide none of them, and the card tells you nothing of a press: read again to learn what was decided.'
  if (!able) {
    return 'The card draws no buttons in this session: the person decides each item in words, '
      + `as the approvals-and-questions skill says. ${never}`
  }
  const where = others.length === 0 ? '' : ` On ${others.join(' and ')} the card has no buttons: there the person decides in words, as the approvals-and-questions skill says.`
  return `The person decides each item with the card's buttons (in ${deciding.join(' and ')}).${where} ${never}`
}

// --- The commands --------------------------------------------------------------------------------------------

const approvalId = /^apr_[0-9A-Za-z]+$/
const decisionId = /^dec_[0-9A-Za-z]+$/
const workItemId = /^wi_[0-9A-Za-z]+$/

const held = (pattern: RegExp, id: string): string => {
  if (!pattern.test(id)) throw new Error(`Not an identifier this card acts on: ${JSON.stringify(id)}`)
  return id
}

/**
 * The command Desktop's Approve or Reject stands for. Desktop sends no reason with Approve and only a reason the
 * person typed with Reject; the card has no field for one, so no `--reason` is ever sent.
 */
export function verdictArgv(id: string, verdict: 'approve' | 'reject', account: string): readonly string[] {
  if (!usableAccount(account)) throw new Error('No usable account to decide as.')
  return ['jason', 'approval', verdict, held(approvalId, id), '--actor', `human:${account}`]
}

/**
 * The command Desktop's option button stands for: the option's label travels as the answer and as the option. The
 * `=` form keeps a label that begins with a dash a value; the CLI reads no response files, so `@` is a letter too.
 */
export function answerArgv(id: string, label: string, account: string): readonly string[] {
  if (!usableAccount(account)) throw new Error('No usable account to decide as.')
  if (!decidableLabel(label)) throw new Error('An option with no label cannot be chosen by a button.')
  return ['jason', 'decision', 'answer', held(decisionId, id), `--answer=${label}`, `--option=${label}`, '--actor', `human:${account}`]
}

/** An option a button can stand for: one with a label to send. One without is answered in words. */
export const decidableLabel = (label: unknown): label is string => typeof label === 'string' && label.length > 0

/** The verbs that decide: no argv the plugin runs outside a press begins with one of these. */
export const isDecidingArgv = (argv: readonly string[]): boolean =>
  argv[0] === 'jason' && ((argv[1] === 'approval' && (argv[2] === 'approve' || argv[2] === 'reject'))
    || (argv[1] === 'decision' && argv[2] === 'answer'))

// --- Reading what the CLI said ---------------------------------------------------------------------------------

/** What one command answered: the item it printed, or the sentence of why not. */
export type Said =
  | { readonly ok: true; readonly item: Item }
  | { readonly ok: false; readonly code: string | null; readonly sentence: string }

const record = (value: unknown): { readonly [key: string]: Json } | null =>
  value !== null && typeof value === 'object' && !Array.isArray(value) ? (value as { readonly [key: string]: Json }) : null
const text = (value: unknown): string | null => (typeof value === 'string' ? value : null)

const parsed = (stdout: string): unknown => {
  try {
    return JSON.parse(stdout)
  } catch {
    return undefined
  }
}

const firstLine = (value: string): string => (value.trim().split(/\r?\n/)[0] ?? '').slice(0, 300)

/**
 * The CLI prints the runtime's answer on stdout: the item on exit 0, `{"error":{"code","message"}}` on a refusal
 * (exit 1) or when the runtime cannot be reached (exit 3); a usage error is a line on stderr (exit 2).
 */
export function saidBy(ran: ProcessRunResult): Said {
  const body = parsed(ran.stdout)
  if (ran.exitCode === 0) {
    const item = record(body)
    return item !== null && typeof item['id'] === 'string'
      ? { ok: true, item }
      : { ok: false, code: null, sentence: 'The command answered something that is not the item.' }
  }
  const error = record(record(body)?.['error'])
  const message = text(error?.['message'])
  if (error !== null && message !== null) return { ok: false, code: text(error['code']), sentence: message }
  const line = firstLine(ran.stderr) || firstLine(ran.stdout)
  return { ok: false, code: null, sentence: line || `The command ended with exit code ${ran.exitCode}.` }
}

async function run($: Reach, argv: readonly string[]): Promise<Said> {
  try {
    return saidBy(await $.process.run(argv))
  } catch (error) {
    return { ok: false, code: null, sentence: `The command did not finish: ${error instanceof Error ? error.message : String(error)}` }
  }
}

export const readApproval = ($: Reach, id: string): Promise<Said> =>
  run($, ['jason', 'approval', 'get', held(approvalId, id)])
export const readDecision = ($: Reach, id: string): Promise<Said> =>
  run($, ['jason', 'decision', 'get', held(decisionId, id)])
const readWorkItem = ($: Reach, id: string): Promise<Said> => run($, ['jason', 'workitem', 'get', held(workItemId, id)])

/** A refusal as the card shows it: the runtime's own sentence and its code, as they are. */
export const refusalSentence = (said: Extract<Said, { ok: false }>): string =>
  said.code === null ? said.sentence : `${said.sentence} (${said.code})`

// --- What was drawn, and whether it still stands ---------------------------------------------------------------

/** The same JSON value: objects by their members whatever the order of the keys, arrays by position. */
export function sameDocument(a: unknown, b: unknown): boolean {
  if (a === b) return true
  if (Array.isArray(a) || Array.isArray(b)) {
    return Array.isArray(a) && Array.isArray(b) && a.length === b.length && a.every((x, i) => sameDocument(x, b[i]))
  }
  const left = record(a)
  const right = record(b)
  if (!left || !right) return false
  const keys = Object.keys(left)
  return keys.length === Object.keys(right).length && keys.every(k => k in right && sameDocument(left[k], right[k]))
}

const pick = (item: Item, keys: readonly string[]): Record<string, Json> =>
  Object.fromEntries(keys.map(key => [key, item[key] ?? null]))

/** What a block of an approval is drawn from: everything of its whole read but when it was read and who decided it. */
const approvalShown = ['id', 'operation', 'work_item_id', 'campaign_id', 'reason', 'subject_hash', 'subject', 'preview',
  'plugin_id', 'campaign_name', 'contact_name', 'send_modes_unset'] as const
/** What a block of a question is drawn from. */
const decisionShown = ['id', 'work_item_id', 'campaign_id', 'question', 'options', 'references', 'thread',
  'campaign_name', 'contact_name'] as const

export const isWaiting = (item: Item): boolean => item['status'] === 'pending'

/** Whether a fresh read still waits and holds what the block drew. */
export const approvalAsDrawn = (drawn: Item, fresh: Item): boolean =>
  isWaiting(fresh) && sameDocument(pick(drawn, approvalShown), pick(fresh, approvalShown))
export const decisionAsDrawn = (drawn: Item, fresh: Item): boolean =>
  isWaiting(fresh) && sameDocument(pick(drawn, decisionShown), pick(fresh, decisionShown))

const SENDS = 'message.send'
const REPLIES = 'conversation.reply'
const isMessage = (operation: unknown): boolean => operation === SENDS || operation === REPLIES

/**
 * Whether the work item no longer holds what a message's approval was asked about: Desktop's check before it
 * approves (`isStale`, `ui/src/screens/attention/message-edit.ts`). The arguments the approval carries and those the
 * item holds are compared whole, and the person by the item's contact.
 */
export function messageMoved(approval: Item, workItem: Item): boolean {
  if (!isMessage(approval['operation'])) return false
  const input = record(record(approval['subject'])?.['input'])
  const asked = record(input?.['args'])
  const holds = record(record(workItem['context'])?.['input'])
  if (!sameDocument(asked ?? {}, holds ?? {})) return true
  const contacts = input?.['contacts']
  const contact = Array.isArray(contacts) ? text(record(contacts[0])?.['id']) : null
  const now = workItem['contact_id']
  return contact !== null && now !== undefined && now !== contact
}

/** Desktop's sentence for a message whose text moved since its approval was asked. */
export const STALE_SENTENCE =
  'The text of this message changed after this approval was asked, so Jason will ask again with the new text.'

// --- The decided line ------------------------------------------------------------------------------------------

const who = (actor: Json | undefined): string => text(record(actor ?? null)?.['id']) ?? 'someone'

/** What a block says once the item no longer waits, from the runtime's own answer: who decided it, never "you". */
export function decidedLine(item: Item): string {
  const status = item['status']
  if (status === 'approved') return `Approved by ${who(item['decided_by'])}`
  if (status === 'rejected') return `Rejected by ${who(item['decided_by'])}`
  if (status === 'answered') {
    const chosen = text(item['chosen_option']) ?? text(item['answer']) ?? ''
    return `Answered by ${who(item['answered_by'])}: ${chosen}`
  }
  return `No longer waiting: ${text(status) ?? 'its state is unknown'}.`
}

// --- One press -------------------------------------------------------------------------------------------------

/** How a press ended, as the block is drawn after it. */
export type Outcome =
  /** The item no longer waits: the line says who decided it, from the runtime's answer; the buttons go. */
  | { readonly kind: 'decided'; readonly line: string; readonly note?: string }
  /** The item still waits but not as drawn: nothing was decided, and the block is drawn again from `fresh`. */
  | { readonly kind: 'redraw'; readonly note: string; readonly fresh: Item }
  /** Nothing was decided, and the item waits as drawn (or could not be read): the note says why. */
  | { readonly kind: 'held'; readonly note: string }

/** What a press answers: its outcome, or `busy` when another press of the item is under way or decided it. */
export type Pressed = Outcome | { readonly kind: 'busy' }

/** The presses of one card: which items have a command in flight, and how each item's last press ended. */
export type Presses = {
  readonly busy: { readonly [id: string]: true }
  readonly settled: { readonly [id: string]: Outcome }
}

export const noPresses: Presses = { busy: {}, settled: {} }

/** Whether a press of the item may start: none is under way, and no decision of it is recorded. */
export const isFree = (presses: Presses, id: string): boolean =>
  presses.busy[id] !== true && presses.settled[id]?.kind !== 'decided'

/** The item taken for one press, or the presses unchanged when it is not free. */
export const claimed = (presses: Presses, id: string): Presses =>
  isFree(presses, id) ? { ...presses, busy: { ...presses.busy, [id]: true } } : presses

/** The press ended: the item is let go, and its outcome kept unless a decision of it is already recorded. */
export function settledWith(presses: Presses, id: string, outcome: Outcome): Presses {
  const { [id]: _done, ...busy } = presses.busy
  const kept = presses.settled[id]?.kind === 'decided'
  return { busy, settled: kept ? presses.settled : { ...presses.settled, [id]: outcome } }
}

/**
 * Where a card keeps its presses: `change` applies a function to the stored value and resolves what it wrote, as
 * `update($, atom, fn)` does (read, apply, write with `ifVersion`, again on a miss).
 */
export type Change = (fn: (presses: Presses) => Presses) => Promise<Presses>

async function claim(change: Change, id: string): Promise<boolean> {
  let won = false
  await change(presses => {
    won = isFree(presses, id)
    return won ? claimed(presses, id) : presses
  })
  return won
}

async function once(change: Change, id: string, press: () => Promise<Outcome>): Promise<Pressed> {
  if (!(await claim(change, id))) return { kind: 'busy' }
  let outcome: Outcome = { kind: 'held', note: 'The press did not finish, so nothing is known to be decided.' }
  try {
    outcome = await press()
    return outcome
  } finally {
    await change(presses => settledWith(presses, id, outcome))
  }
}

const unread = (said: Extract<Said, { ok: false }>): Outcome =>
  ({ kind: 'held', note: `It could not be read again, so nothing was decided: ${refusalSentence(said)}` })

const CHANGED = 'This changed after the card was drawn, so nothing was decided: it is drawn again as it stands now.'

/**
 * After a deciding command: the runtime's answer when it recorded the decision, else the refusal as it is, with a
 * fresh read that shows who decided the item or that it still waits.
 */
async function after($: Reach, decided: Said, reread: () => Promise<Said>): Promise<Outcome> {
  if (decided.ok && !isWaiting(decided.item)) return { kind: 'decided', line: decidedLine(decided.item) }
  const refusal = decided.ok ? 'The command answered, and the item still waits.' : `Refused: ${refusalSentence(decided)}`
  const fresh = await reread()
  if (!fresh.ok) return { kind: 'held', note: `${refusal} It could not be read again: ${refusalSentence(fresh)}` }
  if (!isWaiting(fresh.item)) return { kind: 'decided', line: decidedLine(fresh.item), note: refusal }
  return { kind: 'held', note: `${refusal} It still waits.` }
}

/**
 * One press of Approve or Reject on the block drawn from `drawn`: the approval is read again whole, and so is its
 * work item for a message, and the deciding command runs only when it still waits as drawn. One press per item at a
 * time, and none once a decision of it is recorded.
 */
export function pressApproval(
  $: Reach, change: Change, drawn: Item, verdict: 'approve' | 'reject', account: string,
): Promise<Pressed> {
  const id = held(approvalId, text(drawn['id']) ?? '')
  return once(change, id, async () => {
    const fresh = await readApproval($, id)
    if (!fresh.ok) return unread(fresh)
    if (!isWaiting(fresh.item)) return { kind: 'decided', line: decidedLine(fresh.item) }
    if (!approvalAsDrawn(drawn, fresh.item)) return { kind: 'redraw', note: CHANGED, fresh: fresh.item }
    if (isMessage(fresh.item['operation'])) {
      const workItem = await readWorkItem($, text(fresh.item['work_item_id']) ?? '')
      if (!workItem.ok) {
        return { kind: 'held', note: `The message could not be checked against its work item, so nothing was decided: ${refusalSentence(workItem)}` }
      }
      if (messageMoved(fresh.item, workItem.item)) return { kind: 'held', note: STALE_SENTENCE }
    }
    const decided = await run($, verdictArgv(id, verdict, account))
    return after($, decided, () => readApproval($, id))
  })
}

/**
 * One press of an option on the block drawn from `drawn`: the question is read again, and the answer runs only when
 * it still waits as drawn and the option at `index` is the one the button showed.
 */
export function pressDecision($: Reach, change: Change, drawn: Item, index: number, account: string): Promise<Pressed> {
  const id = held(decisionId, text(drawn['id']) ?? '')
  return once(change, id, async () => {
    const fresh = await readDecision($, id)
    if (!fresh.ok) return unread(fresh)
    if (!isWaiting(fresh.item)) return { kind: 'decided', line: decidedLine(fresh.item) }
    if (!decisionAsDrawn(drawn, fresh.item)) return { kind: 'redraw', note: CHANGED, fresh: fresh.item }
    const options = fresh.item['options']
    const label = Array.isArray(options) ? record(options[index])?.['label'] : undefined
    if (!decidableLabel(label)) return { kind: 'held', note: 'That option is not one this question offers, so nothing was decided.' }
    const decided = await run($, answerArgv(id, label, account))
    return after($, decided, () => readDecision($, id))
  })
}
