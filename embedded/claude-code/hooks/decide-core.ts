// How the decide strip decides: the one place a person's press becomes a deciding command. Nothing here is reached
// from the tool the model calls but the reads that fix the blocks; the strip's Button handlers alone call
// `pressApproval` and `pressDecision`.
//
// This file is the core and imports no engine and no drawing: it is handed the command runner and what the
// environment says, so the rules are tested apart from any surface.

import type { JasonBlock, JasonItem, JasonJson, JasonOutcome, JasonPresses } from '../types'
import { isMark, markOf } from './decide-mark'

/** What a command answered once it exited, any exit code. */
export type RunResult = { readonly exitCode: number; readonly stdout: string; readonly stderr: string }
/**
 * Runs a Jason command by its argument vector, `argv[0]` always `jason`, never through a shell; the caller maps that
 * word to the installation's own program. Rejects when the command cannot start or finish.
 */
export type Run = (argv: readonly string[]) => Promise<RunResult>

/** The variables the rules read, and nothing else. */
export type EnvName = 'USERNAME' | 'USER' | 'JASON_ATTEMPT_ID' | 'JASON_CONFINED' | 'JASON_CHAT_TURN'
/** What the environment says, read once; a variable that is unset is absent. */
export type Environment = { readonly [name in EnvName]?: string }

/** The operating system the session runs on, as the host names it. */
export type Platform = 'windows' | 'macos' | 'linux' | 'wsl' | 'unknown'

/** A JSON value as the CLI prints it. */
export type Json = JasonJson
/** An approval or a question as `jason approval get` or `jason decision get` prints it, whole. */
export type Item = JasonItem

// --- Who presses, and where ------------------------------------------------------------------------------------

/** The longest account name the actor carries: the runtime's limit on an actor's id, as Jason Desktop holds it. */
export const accountLimit = 100

const nameCharacters = /^[\p{L}\p{N}._ -]+$/u

/**
 * Whether the system's account name can stand after `human:` exactly as the system gives it: the rule Jason Desktop
 * names the person by (`usableAccount`). A name outside it is never changed to fit.
 */
export function usableAccount(account: unknown): account is string {
  return typeof account === 'string' && account.length > 0 && account.length <= accountLimit
    && account.trim() === account && nameCharacters.test(account)
}

/**
 * The account the session runs as, `USERNAME` on Windows and `USER` elsewhere, or null when it cannot stand as an
 * actor. A label, as every actor in Jason is: other code in the session can set the environment.
 */
export function accountOf(platform: Platform | undefined, env: Environment): string | null {
  const name = platform === 'windows' ? env.USERNAME : env.USER
  return usableAccount(name) ? name : null
}

/**
 * Whether the session is one of Jason's own runs or a Desktop chat turn: there the plugin registers no tool and
 * draws nothing, since the runtime refuses a person's verb from a run and a run is no place for a person's buttons.
 */
export const isLaunchedRun = (env: Environment): boolean =>
  env.JASON_ATTEMPT_ID !== undefined || env.JASON_CONFINED !== undefined || env.JASON_CHAT_TURN !== undefined

/**
 * The surfaces deciding buttons are drawn on: the desktop app alone, the one surface that draws the card's page. The
 * terminal draws none, so a button there would stand under a letter nobody was shown; every other surface gets a line
 * saying to decide in words, and the text road stays whole.
 */
export const decidingSurfaces: readonly string[] = ['desktop']

export const isDecidingSurface = (surface: string): boolean => decidingSurfaces.includes(surface)

/** What a row of this session whose call did not go through (it errored, or was refused or stopped) says. */
export const NOT_THROUGH = 'This call did not go through, so it has no buttons: decide in words, or ask for the Needs you card again.'

/** What a row says whose call this session never recorded: it was drawn in an earlier session. */
export const EARLIER_SESSION = 'These buttons belonged to an earlier session: ask for the Needs you card again.'

/** What a block says in place of its buttons on a surface that draws none. */
export const IN_WORDS = 'Decide these in words in the conversation: no buttons to decide with are drawn here.'

// --- The commands --------------------------------------------------------------------------------------------

// An id as the runtime writes it (`PublicId`): the prefix, an underscore and a ULID of 26 uppercase Crockford
// characters, nothing longer, so nothing absurd reaches an argv or a drawn line.
const ulid = '[0-9A-HJKMNP-TV-Z]{26}'
const approvalId = new RegExp(`^apr_${ulid}$`)
const decisionId = new RegExp(`^dec_${ulid}$`)
const workItemId = new RegExp(`^wi_${ulid}$`)

export const isApprovalId = (id: unknown): id is string => typeof id === 'string' && approvalId.test(id)
export const isDecisionId = (id: unknown): id is string => typeof id === 'string' && decisionId.test(id)
/** An id the strip acts on: an approval's or a question's, of the runtime's shape. */
export const isItemId = (id: unknown): id is string => isApprovalId(id) || isDecisionId(id)

const held = (pattern: RegExp, id: string): string => {
  if (!pattern.test(id)) throw new Error('Not an identifier this strip acts on.')
  return id
}

/**
 * The command Desktop's Approve or Reject stands for. Desktop sends no reason with Approve and only a reason the
 * person typed with Reject; the strip has no field for one, so no `--reason` is ever sent.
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
export function saidBy(ran: RunResult): Said {
  const body = parsed(ran.stdout)
  if (ran.exitCode === 0) {
    const item = record(body)
    return item !== null && typeof item['id'] === 'string'
      ? { ok: true, item }
      : { ok: false, code: null, sentence: 'The command answered something that is not the item.' }
  }
  const error = record(record(body)?.['error'])
  const message = text(error?.['message'])
  if (error !== null && message !== null) {
    // A refusal that names a field says why in its first detail; Desktop appends that detail, and so does the strip.
    const details = error['details']
    const why = Array.isArray(details) ? text(record(details[0])?.['message']) : null
    return { ok: false, code: text(error['code']), sentence: why ? `${message} ${why}` : message }
  }
  const line = firstLine(ran.stderr) || firstLine(ran.stdout)
  return { ok: false, code: null, sentence: line || `The command ended with exit code ${ran.exitCode}.` }
}

async function said(run: Run, argv: readonly string[]): Promise<Said> {
  try {
    return saidBy(await run(argv))
  } catch (error) {
    return { ok: false, code: null, sentence: `The command did not finish: ${error instanceof Error ? error.message : String(error)}` }
  }
}

export const readApproval = (run: Run, id: string): Promise<Said> =>
  said(run, ['jason', 'approval', 'get', held(approvalId, id)])
export const readDecision = (run: Run, id: string): Promise<Said> =>
  said(run, ['jason', 'decision', 'get', held(decisionId, id)])
// The work item's id comes from the approval's own read; one of another shape is a read that failed, not a throw.
const readWorkItem = async (run: Run, id: string): Promise<Said> => workItemId.test(id)
  ? said(run, ['jason', 'workitem', 'get', id])
  : { ok: false, code: null, sentence: 'The approval names no work item by an id of its shape.' }

/** A refusal as the strip shows it: the runtime's own sentence and its code, as they are. */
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

/** What a block of an approval stands on: everything of its whole read but when it was read and who decided it. */
const approvalShown = ['id', 'operation', 'work_item_id', 'campaign_id', 'reason', 'subject_hash', 'subject', 'preview',
  'plugin_id', 'campaign_name', 'contact_name', 'send_modes_unset'] as const
/** What a block of a question stands on. */
const decisionShown = ['id', 'work_item_id', 'campaign_id', 'question', 'options', 'references', 'thread',
  'campaign_name', 'contact_name'] as const

export const isWaiting = (item: Item): boolean => item['status'] === 'pending'

/**
 * Whether a fresh read still waits and holds what the block was fixed from at the strip's call. This is beside the
 * mark, never instead of it: the mark holds the press to the card the person read, this to the block's own read.
 */
export const approvalAsDrawn = (drawn: Item, fresh: Item): boolean =>
  isWaiting(fresh) && sameDocument(pick(drawn, approvalShown), pick(fresh, approvalShown))
export const decisionAsDrawn = (drawn: Item, fresh: Item): boolean =>
  isWaiting(fresh) && sameDocument(pick(drawn, decisionShown), pick(fresh, decisionShown))

const SENDS = 'message.send'
const REPLIES = 'conversation.reply'
const isMessage = (operation: unknown): boolean => operation === SENDS || operation === REPLIES

/** What the block of every approval but a letter says in place of buttons. */
export const NOT_A_LETTER = 'This one is decided in Jason Desktop or in words.'

/**
 * Whether the work item no longer holds what a message's approval was asked about: Desktop's check before it
 * approves (`isStale`). The arguments the approval carries and those the item holds are compared whole, and the
 * person by the item's contact.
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

/** What a block says when the item no longer has the mark the card gave it: nothing is decided. */
export const CHANGED_SENTENCE =
  'This changed after the card showed it, so nothing was decided: ask for the card again and look at it as it stands now.'

// --- The decided line ------------------------------------------------------------------------------------------

/**
 * The words a plain name could be mistaken for: the actor form's type words, as the contract's `ActorType` has them
 * (Jason.Contracts/Api/Enums.cs: Human, Role, System, Attempt, Plugin, written in snake case), and "someone", the
 * strip's own word for an actor it cannot name. Matched whatever the case.
 */
const actorWords: readonly string[] = ['human', 'role', 'system', 'attempt', 'plugin', 'someone']

/**
 * Who decided, as the strip draws it. A person by their name alone, as the account they decided under has it: the
 * runtime's `human:ada` is drawn "ada", while the command itself still names the actor `human:<account>`. Anything else
 * keeps the runtime's form, its type first (`role:manager`, `system`), so a role or the system is never drawn as a
 * person; and so does a person's id that could be read as another actor: one the strip would not stand as a person
 * (`usableAccount`), so no text that could not be an account's name, `role:x` say, is ever drawn as one, and one that
 * is an actor word, so an account named "system" is drawn "human:system", never "system".
 */
const who = (actor: Json | undefined): string => {
  const type = text(record(actor ?? null)?.['type'])
  const id = text(record(actor ?? null)?.['id'])
  if (type === 'human' && usableAccount(id) && !actorWords.includes(id.toLowerCase())) return id
  return type !== null && id !== null ? `${type}:${id}` : id ?? type ?? 'someone'
}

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

// --- The blocks, fixed at the call -----------------------------------------------------------------------------

/** What the model passed for one item: its id and the mark the card gave it. */
export type Asked = { readonly id: string; readonly mark: string | null }

/** The most items one call of the strip reads: as many as the card lists at once. */
export const askedLimit = 10

/** The items of the tool's input, held to their shape: unknown members ignored, a repeated id kept once. */
export function askedOf(input: unknown): readonly Asked[] {
  const items = record(input)?.['items']
  if (!Array.isArray(items)) return []
  const seen = new Set<string>()
  const asked: Asked[] = []
  for (const entry of items) {
    const id = text(record(entry)?.['id'])
    if (id === null || seen.has(id)) continue
    seen.add(id)
    const mark = record(entry)?.['mark']
    asked.push({ id, mark: isMark(mark) ? mark : null })
    if (asked.length === askedLimit) break
  }
  return asked
}

const operations: Readonly<Record<string, string>> = {
  'message.send': 'Message',
  'conversation.reply': 'Reply',
  'social_invitation.send': 'LinkedIn invite',
  'campaign.activate': 'Start sequence',
  'campaign.enroll': 'Add to sequence',
  'enrollment.stop': 'Stop sequence',
  'audience.search': 'Find people',
}

/** The text at `path`, read through objects only; null where the path meets anything else or an empty text. */
const textAt = (item: Item, ...path: readonly string[]): string | null => {
  let here: Json | undefined = item
  for (const name of path) here = record(here ?? null)?.[name]
  const found = text(here)
  return found === '' ? null : found
}

/**
 * The one line that names an item: what and to whom, with the subject for a letter; a question's sentence. Every part
 * is a field the mark holds or the hashed subject: the person is the preview's contact, frozen at the park, never
 * the contact's name as it reads now.
 */
export function nameLine(item: Item): string {
  if (isDecisionId(item['id'])) return `Question: ${text(item['question']) ?? item['id']}`
  const operation = text(item['operation']) ?? ''
  const what = Object.hasOwn(operations, operation) ? operations[operation]! : operation
  const to = textAt(item, 'preview', 'contact', 'name') ?? textAt(item, 'preview', 'contact', 'value')
  const subject = textAt(item, 'subject', 'input', 'args', 'message', 'subject')
  return [to === null ? what : `${what} to ${to}`, subject].filter(part => part !== null && part !== '').join(' · ')
}

/** A block of the strip, fixed at its call: one that may draw buttons, or one that says why it draws none. */
export type Block = JasonBlock

const NOT_WHOLE = 'The card did not give this one a mark, so it has no button here: open it in the card first.'

/**
 * The block of what the model passed that has not the shape of an approval's or a question's id. It is named by a
 * fixed sentence, never by the words passed: the strip is the place a person reads as Jason's word, not the model's.
 */
export const NOT_AN_ID: Block = {
  kind: 'shut', id: '', line: 'Not an approval or a question',
  note: 'What was passed here is not the id of an approval or a question, so it has no button.',
}

/**
 * The block of one asked item, from one read made at the call. Only an item that waits, reads whole and still has
 * the mark the card gave it opens; every other is shut with the reason, and nothing is decided either way.
 */
export async function blockOf(run: Run, asked: Asked): Promise<Block> {
  const { id } = asked
  if (!isItemId(id)) return NOT_AN_ID
  const read = isApprovalId(id) ? await readApproval(run, id) : await readDecision(run, id)
  if (!read.ok) return { kind: 'shut', id, line: id, note: `It could not be read: ${refusalSentence(read)}` }
  const line = nameLine(read.item)
  if (read.item['id'] !== id) return { kind: 'shut', id, line, note: 'The read answered another item.' }
  if (!isWaiting(read.item)) return { kind: 'shut', id, line, note: decidedLine(read.item) }
  // The card shows a letter whole and no other approval: a search's size, a sequence's start, an invitation's note
  // are drawn in Jason Desktop alone, so no button stands for them here, whatever mark the model passed.
  if (isApprovalId(id) && !isMessage(read.item['operation'])) return { kind: 'shut', id, line, note: NOT_A_LETTER }
  if (asked.mark === null) return { kind: 'shut', id, line, note: NOT_WHOLE }
  if ((await markOf(read.item)) !== asked.mark) return { kind: 'shut', id, line, note: CHANGED_SENTENCE }
  const raw = read.item['options']
  const options = isDecisionId(id) && Array.isArray(raw)
    ? raw.map(option => { const label = record(option)?.['label']; return decidableLabel(label) ? label : null })
    : []
  if (isDecisionId(id) && !options.some(label => label !== null)) {
    return { kind: 'shut', id, line, note: 'This question has no option to press: answer it in words.' }
  }
  return { kind: 'open', id, mark: asked.mark, line, drawn: read.item, options }
}

/**
 * What stands in the way of every button of a call: no installation to run, no usable account, or a session the
 * desktop app does not draw when the model calls.
 */
export type Gate = { readonly account: string | null; readonly installation: string | null; readonly desktop: boolean }

/**
 * The tool's one answer to the model: where the person's buttons are, and nothing of any press. It never points at
 * buttons that are not drawn.
 */
export function answerSentence(blocks: readonly Block[], gate: Gate): string {
  const never = 'You decide none of them; read them again later to learn what was decided.'
  const words = 'The person decides in words, as the approvals-and-questions skill says.'
  if (gate.installation !== null) return `No buttons to decide with are drawn: ${gate.installation} ${words} ${never}`
  if (gate.account === null) return `No buttons to decide with are drawn: this session's account name cannot stand as the person. ${words} ${never}`
  if (!gate.desktop) return `No buttons to decide with are drawn: this session is not open in Claude Code's desktop app. ${words} ${never}`
  const open = blocks.filter(block => block.kind === 'open').length
  const why = 'decided, changed since the card, not shown whole, or decided in Jason Desktop or in words'
  if (open === 0) return `None of these has a button (${why}); call show_needs again for what waits. ${never}`
  const rest = blocks.length - open
  const shut = rest === 0 ? '' : ` ${rest} of them ha${rest === 1 ? 's' : 've'} none (${why}).`
  return `The person's buttons for ${open === 1 ? 'this item are' : `${open} items are`} under this call, in Claude Code's desktop app.${shut} ${never}`
}

// --- One press -------------------------------------------------------------------------------------------------

/**
 * How a press ended, as the block is drawn after it: `decided` (who decided it, with the runtime's status, approved,
 * rejected or answered; the buttons go), `gone` (it no longer waits for another reason, superseded say, and nobody
 * decided it: the buttons go), `changed` (not what the card showed, nothing decided, the buttons go) or `held`
 * (nothing decided, the item still waits).
 */
export type Outcome = JasonOutcome

/** The outcome of a read that no longer waits: decided, with who decided it and how, or gone. */
const ended = (item: Item, note?: string): Outcome => {
  const status = item['status']
  const line = decidedLine(item)
  const noted = note === undefined ? {} : { note }
  if (status === 'approved' || status === 'rejected' || status === 'answered') return { kind: 'decided', status, line, ...noted }
  return { kind: 'gone', line, ...noted }
}

/**
 * Whether a settled outcome is drawn in the success colour: an approval and an answer let the work go on, while a
 * rejection ends it, so its line is drawn in the plain text colour, never in the colour that says all went well.
 */
export const isDrawnAsSuccess = (outcome: Outcome | undefined): boolean => outcome?.kind === 'decided' && outcome.status !== 'rejected'

/**
 * What a press answers: its outcome, or `busy` when it may not start: inside the wait after the last press of the
 * strip (R1), another press of the item under way, its block done, or (Reject) its block not standing at the question.
 */
export type Pressed = Outcome | { readonly kind: 'busy' }

/**
 * The presses of the session: which items have a command in flight, whichever block the press came from; how each
 * block's last press of an item ended (`settled`, by the block's slot); which blocks stand at Desktop's question before
 * a Reject (`rejecting`, by slot); and the moment of the last press of any button of the strip that counted
 * (`pressed`, in the engine clock's milliseconds, 0 for none).
 */
export type Presses = JasonPresses

export const noPresses: Presses = { busy: {}, settled: {}, rejecting: {}, pressed: 0 }

/** The slot of one item in one block: the strip's call and the item. */
export const slotOf = (call: string, id: string): string => `${call} ${id}`

/** An outcome after which the block draws no buttons for the item. */
export const isFinal = (outcome: Outcome | undefined): boolean =>
  outcome?.kind === 'decided' || outcome?.kind === 'gone' || outcome?.kind === 'changed'

/** Whether a press may start: no command of the item is in flight, and its block has not ended for it. */
export const isFree = (presses: Presses, id: string, slot: string): boolean =>
  presses.busy[id] !== true && !isFinal(presses.settled[slot])

const without = <T>(values: { readonly [key: string]: T }, key: string): { readonly [key: string]: T } => {
  const { [key]: _gone, ...rest } = values
  return rest
}

/**
 * Desktop's own question between Reject and the act. A rejection ends the work and nothing in the runtime takes it
 * back, where an approval releases only the frozen subject; so Reject is two presses, as in Desktop, and Approve one.
 */
export const REJECT_QUESTION = 'Reject this? It ends the work, and a rejection cannot be taken back.'

/**
 * The buttons' words, as Jason Desktop has them. The first row is Approve then Reject; the question's row is Approve,
 * Cancel and Reject, in which Approve is the same button, Cancel stands where the first Reject stood, and only the last
 * Reject confirms (R2, by place: in one block a place never changes its meaning to a different decision).
 */
export const APPROVE_LABEL = 'Approve'
export const REJECT_LABEL = 'Reject'
export const CANCEL_LABEL = 'Cancel'

/**
 * R1, by time, one rule for every button of the strip: how long any press (Approve, the first Reject, Cancel, the
 * confirming Reject, an option of a question) is held after the strip's moment: the last press of any button of the
 * strip in the session, whichever block or call it came from, or the end of the strip's last deciding command,
 * whichever is later (a block is drawn again, and the rows under it move, only when its command ends). The second
 * click of a double click, a click repeated on a slow screen, or one that lands on a row that slid under the pointer
 * comes well inside it, so a double click is one click wherever the row stands; a press meant a second later acts.
 * The question is a press, so Reject's own wait is this same rule.
 */
export const decideWaitMs = 1_000

const isMoment = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && value >= 0

/**
 * A press's moment as the engine's clock read it, by its shape, as a command's end is read: anything but a moment (no
 * reading, a value that is not a finite number, one below zero) is no moment, and a press with no moment does nothing
 * and changes nothing, whichever the button.
 */
export const momentOf = (value: unknown): number | null => (isMoment(value) ? value : null)

/**
 * The strip's moment, the later of the last press that counted and the last deciding command's end, read by its shape:
 * anything but a moment reads as no press yet.
 */
export const lastPressOf = (presses: Presses): number => {
  const at: unknown = presses.pressed
  return isMoment(at) ? at : 0
}

/**
 * Whether a press at `now`, of any button of the strip, may act by R1: the strip has no moment yet, or `decideWaitMs`
 * has passed since it. The clock is strict: a press by a clock read as earlier than the moment never acts, as what the
 * wait guards cannot be taken back; it only sets the moment to its own (`isSetBack`), so a clock set back costs one
 * press and a second, never the hour. (The connect strip's wait lets such a press through: connect-core.ts.)
 */
export const mayDecideAt = (last: number, now: number): boolean => last <= 0 || (now >= last && now - last >= decideWaitMs)

/**
 * S3: whether a press at `now` comes by a clock read as earlier than the strip's moment, a clock set back. A press of
 * any button then does nothing, and its own moment becomes the strip's, so a press a second later acts. The moment only
 * moves back this way, never forward, so a held press still never keeps a quick hand out, and the strip recovers by
 * itself, a strip of questions too.
 */
export const isSetBack = (last: number, now: number): boolean => last > 0 && now < last

/** A press that counted: its moment is the last press's now, whatever it did. */
const counted = (presses: Presses, now: number): Presses => ({ ...presses, pressed: now })

/**
 * R1 for one press of any button at `now`, in the one guarded update that makes it: inside the wait it does nothing and
 * changes nothing, the moment included, so a quick hand still gets through a second after the press before; by a clock
 * set back it does nothing and its moment becomes the strip's (S3); past the wait it counts, whatever else it does, and
 * `acts` says what that is.
 */
function byTime(presses: Presses, now: number, acts: (pressed: Presses) => Presses): Presses {
  const last = lastPressOf(presses)
  if (isSetBack(last, now)) return counted(presses, now)
  if (!mayDecideAt(last, now)) return presses
  return acts(counted(presses, now))
}

/** Whether the block stands at the question. Only `true` is the question; a value of an earlier shape is none. */
export const isAsking = (presses: Presses, slot: string): boolean => presses.rejecting[slot] === true

/**
 * The first press of Reject, at `now`: its block asks the question and nothing runs, no read and no command. R1 holds
 * it as it holds every button. Past the wait it counts as a press, and asks nothing while a command of the item is in
 * flight or once the block ended for it.
 */
export const askedToReject = (presses: Presses, id: string, slot: string, now: number): Presses =>
  byTime(presses, now, pressed => (isFree(pressed, id, slot) ? { ...pressed, rejecting: { ...pressed.rejecting, [slot]: true } } : pressed))

/**
 * Cancel, or Approve at the question, at `now`: the question goes, and the block's Approve and Reject come back.
 * R1 holds it as it holds every button; past the wait it counts as a press.
 */
export const rejectCancelled = (presses: Presses, slot: string, now: number): Presses =>
  byTime(presses, now, pressed => ({ ...pressed, rejecting: without(pressed.rejecting, slot) }))

/** What a deciding press stands for: one of an approval's verdicts, or a question's answer. */
type Step = 'approve' | 'reject' | 'answer'

/**
 * Whether a deciding press, past R1's wait, may start: the item is free; a Reject only from a block that stands at the
 * question, and an Approve only from one that does not (a drawing older than the question is no press of the person's).
 */
const mayStart = (presses: Presses, id: string, slot: string, step: Step): boolean => {
  if (!isFree(presses, id, slot)) return false
  if (step === 'reject') return isAsking(presses, slot)
  if (step === 'approve') return !isAsking(presses, slot)
  return true
}

/** The item taken for one press: in flight, and its block's question gone with the press. */
const claimed = (presses: Presses, id: string, slot: string): Presses =>
  ({ ...presses, busy: { ...presses.busy, [id]: true }, rejecting: without(presses.rejecting, slot) })

/**
 * The press's command ended at `ended`: the item is let go, the outcome kept unless the block already ended for it, and
 * the strip's moment is the later of the last press and this end. The block is drawn again only now, and the rows under
 * it move, so R1 counts from here too: for a second after a block settles no button of the strip acts.
 */
export function settledWith(presses: Presses, id: string, slot: string, outcome: Outcome, ended: number): Presses {
  const kept = isFinal(presses.settled[slot])
  return {
    ...presses,
    busy: without(presses.busy, id),
    settled: kept ? presses.settled : { ...presses.settled, [slot]: outcome },
    pressed: Math.max(lastPressOf(presses), ended),
  }
}

/**
 * Where the strip keeps its presses: `change` applies a function to the stored value and resolves what it wrote, as
 * `update($, atom, fn)` does (read, apply, write with `ifVersion`, again on a miss).
 */
export type Change = (fn: (presses: Presses) => Presses) => Promise<Presses>

/**
 * One guarded update, R1 first, by the rule every button keeps (`byTime`): inside the wait the press does nothing and
 * changes nothing, and by a clock set back it only sets the moment back to its own. Past the wait the press counts,
 * whether or not the item may start, and only then is the item taken.
 */
async function claim(change: Change, id: string, slot: string, step: Step, now: number): Promise<boolean> {
  let won = false
  await change(presses => {
    won = false
    return byTime(presses, now, pressed => {
      won = mayStart(pressed, id, slot, step)
      return won ? claimed(pressed, id, slot) : pressed
    })
  })
  return won
}

/** The moment a command ended, by the engine's clock; the press's own moment where the clock cannot be read. */
async function endOf(clock: () => Promise<number>, now: number): Promise<number> {
  try {
    const read: unknown = await clock()
    return isMoment(read) ? read : now
  } catch {
    return now
  }
}

async function once(
  change: Change, id: string, slot: string, step: Step, now: number, clock: () => Promise<number>, press: () => Promise<Outcome>,
): Promise<Pressed> {
  if (!(await claim(change, id, slot, step, now))) return { kind: 'busy' }
  let outcome: Outcome = { kind: 'held', note: 'The press did not finish, so nothing is known to be decided.' }
  try {
    outcome = await press()
    return outcome
  } finally {
    // The command's end, written in the same update that settles the block.
    const ended = await endOf(clock, now)
    await change(presses => settledWith(presses, id, slot, outcome, ended))
  }
}

const unread = (said: Extract<Said, { ok: false }>): Outcome =>
  ({ kind: 'held', note: `It could not be read again, so nothing was decided: ${refusalSentence(said)}` })

/**
 * After a deciding command: the runtime's answer when it recorded the decision, else the refusal as it is, with a
 * fresh read that shows who decided the item or that it still waits.
 */
async function after(decided: Said, reread: () => Promise<Said>): Promise<Outcome> {
  if (decided.ok && !isWaiting(decided.item)) return ended(decided.item)
  const refusal = decided.ok ? 'The command answered, and the item still waits.' : `Refused: ${refusalSentence(decided)}`
  const fresh = await reread()
  if (!fresh.ok) return { kind: 'held', note: `${refusal} It could not be read again: ${refusalSentence(fresh)}` }
  if (!isWaiting(fresh.item)) return ended(fresh.item, refusal)
  return { kind: 'held', note: `${refusal} It still waits.` }
}

/**
 * A press of one block: the block as fixed at the call, the call it belongs to, the account it decides as, the moment
 * it was pressed, in the engine clock's milliseconds, and the clock its command's end is read by.
 */
export type Press = {
  readonly call: string
  readonly block: Extract<Block, { kind: 'open' }>
  readonly account: string
  readonly at: number
  readonly clock: () => Promise<number>
}

/**
 * One press of Approve, or the second press of Reject: the approval is read again whole, and so is its letter's work
 * item, and the deciding command runs only when it still waits, still has the card's mark and holds what the block
 * was fixed from. One press per item at a time, none once the block ended for it, none inside R1's wait after the last
 * press of the strip (`decideWaitMs`), and a Reject only from a block that stands at Desktop's question (`askedToReject`).
 */
export function pressApproval(run: Run, change: Change, { call, block, account, at, clock }: Press, verdict: 'approve' | 'reject'): Promise<Pressed> {
  const id = held(approvalId, block.id)
  return once(change, id, slotOf(call, id), verdict, at, clock, async () => {
    const fresh = await readApproval(run, id)
    if (!fresh.ok) return unread(fresh)
    if (fresh.item['id'] !== id) return { kind: 'held', note: 'The read answered another item, so nothing was decided.' }
    if (!isWaiting(fresh.item)) return ended(fresh.item)
    // A letter alone, as at the call: a block of anything else is never opened, and one made otherwise decides nothing.
    if (!isMessage(fresh.item['operation'])) return { kind: 'changed', note: NOT_A_LETTER }
    if ((await markOf(fresh.item)) !== block.mark || !approvalAsDrawn(block.drawn, fresh.item)) {
      return { kind: 'changed', note: CHANGED_SENTENCE }
    }
    const workItem = await readWorkItem(run, text(fresh.item['work_item_id']) ?? '')
    if (!workItem.ok) {
      return { kind: 'held', note: `The message could not be checked against its work item, so nothing was decided: ${refusalSentence(workItem)}` }
    }
    if (messageMoved(fresh.item, workItem.item)) return { kind: 'changed', note: STALE_SENTENCE }
    const decided = await said(run, verdictArgv(id, verdict, account))
    return after(decided, () => readApproval(run, id))
  })
}

/**
 * One press of an option: the question is read again, and the answer runs only when it still waits, still has the
 * card's mark, holds what the block was fixed from, and the option at `index` is the one the button showed.
 */
export function pressDecision(run: Run, change: Change, { call, block, account, at, clock }: Press, index: number): Promise<Pressed> {
  const id = held(decisionId, block.id)
  return once(change, id, slotOf(call, id), 'answer', at, clock, async () => {
    const fresh = await readDecision(run, id)
    if (!fresh.ok) return unread(fresh)
    if (fresh.item['id'] !== id) return { kind: 'held', note: 'The read answered another item, so nothing was decided.' }
    if (!isWaiting(fresh.item)) return ended(fresh.item)
    if ((await markOf(fresh.item)) !== block.mark || !decisionAsDrawn(block.drawn, fresh.item)) {
      return { kind: 'changed', note: CHANGED_SENTENCE }
    }
    const options = fresh.item['options']
    const label = Array.isArray(options) ? record(options[index])?.['label'] : undefined
    if (!decidableLabel(label) || label !== block.options[index]) {
      return { kind: 'held', note: 'That option is not one this question offers, so nothing was decided.' }
    }
    const decided = await said(run, answerArgv(id, label, account))
    return after(decided, () => readDecision(run, id))
  })
}
