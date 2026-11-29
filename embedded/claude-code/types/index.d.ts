// The plugin's values in $.state. The contract must be one self-contained file, so each card owns
// its own region below: the Needs you card edits only its region, the Start card only its own.

// --- Needs you card (hooks/needs-you.tsx) ---
// What the card draws, read once by the tool's run and kept per tool call. Plain data only: the
// words are already cleaned of control characters and cut to a bounded length.
export type NeedsYouApproval = {
  /** apr_..., checked against its shape before it was kept. */
  id: string
  /** The operation in Desktop's words (Message, Reply, LinkedIn invite, ...), else the code. */
  what: string
  /** The person it reaches, as Desktop words it: "Name, value". */
  to: string | null
  from: string | null
  /** The channel in Desktop's words (Email, LinkedIn). */
  channel: string | null
  campaign: string | null
  /** Where an email lands (a reply under an earlier letter, or a letter of its own), in Desktop's words. */
  follows: string | null
  /** True where the letter goes under an earlier subject, so its own subject is not sent. */
  subjectNotSent: boolean
  subject: string | null
  /** The letter, whole (bounded only by a very generous safety cut). Drawn as plain text. */
  body: string | null
  /** What the act is, where the operation has no letter. */
  intent: string | null
  /** The reviewers' doubts, in Desktop's words. */
  doubts: { said: string; note: string | null }[]
  /** The approval's own read failed: only what the list said is known. */
  detailUnread: boolean
}
export type NeedsYouQuestion = {
  /** dec_..., checked against its shape before it was kept. */
  id: string
  question: string
  campaign: string | null
  to: string | null
  options: { label: string; detail: string | null }[]
  /** The question's own read failed: its options are not known. */
  detailUnread: boolean
}
export type NeedsYouState =
  | {
      status: 'ok'
      approvals: NeedsYouApproval[]
      questions: NeedsYouQuestion[]
      /** The list had a next page: more is waiting than is shown. */
      hasMore: boolean
    }
  | { status: 'unavailable'; line: string }
// --- end of Needs you card ---

// --- Start card (hooks/start.tsx) ---
export type StartState = Record<string, never>
// --- end of Start card ---

declare module 'claude-code' {
  interface PluginState {
    jason: {
      needsYou: StateFamily<Shaped<NeedsYouState | null>>
      start: Shaped<StartState>
    }
  }
}
