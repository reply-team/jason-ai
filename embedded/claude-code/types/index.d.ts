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
  to: string | null
  campaign: string | null
  /** The letter's first lines, or the runtime's own one-line summary where there is no letter. */
  lines: string[]
}
export type NeedsYouQuestion = {
  /** dec_..., checked against its shape before it was kept. */
  id: string
  question: string
  campaign: string | null
  to: string | null
  options: { label: string; detail: string | null }[]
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
