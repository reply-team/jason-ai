// The plugin's values in $.state. The contract must be one self-contained file, so each card owns
// its own region below: the Needs you card edits only its region, the Start card only its own.

// --- Needs you card (hooks/needs-you.tsx) ---
export type NeedsYouState = Record<string, never>
// --- end of Needs you card ---

// --- Start card (hooks/start.tsx) ---
/** The two channels the Reply CLI lists accounts for, in the order the card shows them. */
export type StartChannel = 'email' | 'linkedin'

/** One account as `reply account list --json` lists it; `status` is Reply's own `reply_status`. */
export type StartAccount = {
  channel: string
  name: string
  address: string
  status: string
}

/** One link made and not used yet, as `reply account pending --json` lists it, never with its link. */
export type StartPending = {
  channel: StartChannel
  name: string
  kind: 'connect' | 'reconnect' | null
  expiresAt: string | null
  expired: boolean
}

/** What the last read of the Reply CLI found. */
export type StartFacts = {
  /**
   * `current`: started and at or above the minimum; `missing`: not found; `refused`: found and never started (a batch
   * file npm did not write, or no Node); `below`: older than the minimum, or its version could not be read.
   */
  cli: 'current' | 'missing' | 'refused' | 'below'
  /** The sentence the card says for a CLI that is not current; null when it is. */
  cliLine: string | null
  version: string | null
  /** Read whenever the CLI starts, below the minimum too. */
  signedIn: boolean
  user: string | null
  profile: string | null
  /** The rest is read only while signed in with a current CLI. */
  accounts: StartAccount[]
  /** The channels the Reply account's plan or role does not include. */
  absent: StartChannel[]
  /** The channels whose accounts could not be read. */
  unread: StartChannel[]
  pending: StartPending[]
}

/** The Start card's one value: the last read, and what stands between a press and its redraw. */
export type StartState = {
  facts: StartFacts | null
  /** A press is being carried out; the card offers no act meanwhile. */
  isBusy: boolean
  /** What the last press came to: a refusal, or what the person does next. */
  line: string | null
  /** The LinkedIn account's name field is open. */
  isNaming: boolean
}
// --- end of Start card ---

declare module 'claude-code' {
  interface PluginState {
    jason: {
      needsYou: Shaped<NeedsYouState>
      start: Shaped<StartState>
    }
  }
}
