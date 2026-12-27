// The plugin's values in $.state. The contract must be one self-contained file, so each strip owns its own region
// below: each strip edits only its own region.

// --- Decide strip (hooks/decide.tsx, hooks/decide-core.ts) ---
/** A JSON value as the CLI prints it. */
export type JasonJson = null | boolean | number | string | readonly JasonJson[] | { readonly [key: string]: JasonJson }
/** An approval or a question as `jason approval get` or `jason decision get` prints it, whole. */
export type JasonItem = { readonly [key: string]: JasonJson }

/** A block of the strip, fixed at its call: one that may draw buttons, or one that says why it draws none. */
export type JasonBlock =
  | {
    readonly kind: 'open'
    readonly id: string
    /** The mark the card gave the item, which its text still had at the call. */
    readonly mark: string
    /** The one line that names the item. */
    readonly line: string
    /** The item as read at the call. */
    readonly drawn: JasonItem
    /** A question's option labels by position, null where an option has none; empty for an approval. */
    readonly options: readonly (string | null)[]
  }
  | { readonly kind: 'shut'; readonly id: string; readonly line: string; readonly note: string }

/** How a press ended, as its block is drawn after it. */
export type JasonOutcome =
  | {
    readonly kind: 'decided'
    /** The runtime's status of the item: a rejection's line is drawn plainly, the others in the success colour. */
    readonly status: 'approved' | 'rejected' | 'answered'
    readonly line: string
    readonly note?: string
  }
  | { readonly kind: 'gone'; readonly line: string; readonly note?: string }
  | { readonly kind: 'changed'; readonly note: string }
  | { readonly kind: 'held'; readonly note: string }

/**
 * The presses of the session: items with a command in flight, each block's last outcome by its slot, the blocks that
 * stand at Desktop's question before a Reject, by slot, and the strip's moment: the later of the last press of any
 * button of the strip that counted and the end of its last deciding command, in the engine clock's milliseconds, 0 for
 * none (for a second after it no deciding press acts).
 */
export type JasonPresses = {
  readonly busy: { readonly [id: string]: true }
  readonly settled: { readonly [slot: string]: JasonOutcome }
  readonly rejecting: { readonly [slot: string]: true }
  readonly pressed: number
}

/** One call of the strip, fixed when the model made it. */
export type JasonDecideCall = {
  /** The account the presses decide as, or null when the session's account name cannot stand as a person. */
  readonly account: string | null
  /** The installation's program and data directory, or null when the plugin has none. */
  readonly installation: { readonly executable: string; readonly dataDir: string } | null
  readonly blocks: readonly JasonBlock[]
}
// --- end of Decide strip ---

// --- Connect strip (hooks/connect.tsx, hooks/connect-core.ts) ---
/** The two channels the provider's program connects accounts on, in the order the strip shows them. */
export type JasonConnectChannel = 'email' | 'linkedin'

/** One connection made and not finished yet, as `reply account pending --json` lists it: never with its link. */
export type JasonConnectPending = {
  readonly channel: JasonConnectChannel
  readonly name: string
  readonly kind: 'connect' | 'reconnect' | null
  readonly expiresAt: string | null
  readonly expired: boolean
}

/** What one read of the provider's program found. */
export type JasonConnectFacts = {
  /**
   * `current`: started and at or above the minimum; `missing`: not on the PATH; `unrun`: could not be run or did not
   * answer in time, which the engine does not tell apart from a program that is not there; `refused`: found and never
   * started (a batch file npm did not write, or no Node); `below`: older than the minimum, or its version unread.
   */
  readonly program: 'current' | 'missing' | 'unrun' | 'refused' | 'below'
  /** Why a program that was found was not started, in the strip's own sentence; null for every other state. */
  readonly refused: string | null
  readonly version: string | null
  /**
   * The Reply account the strip reads and acts on, by its Reply CLI profile: the one Jason uses, as Jason Desktop's one
   * Reply card outside Accounts takes it. Null where the program was asked nothing of an account, or which account it
   * is could not be read.
   */
  readonly account: string | null
  /**
   * What could not be read: `account`, which Reply account Jason uses; `sending`, which one the card's agent
   * sends through; `auth`, that account's sign-in; `time`, anything of
   * them within the time a row that draws Go too may wait.
   */
  readonly notRead: readonly ('account' | 'sending' | 'auth' | 'time')[]
  /** The account the card's agent sends LinkedIn through, where it is another than `account`; null otherwise. */
  readonly linkedInAccount: string | null
  /** The Reply CLI holds no profile of the account's name (its `usage.profile`): not signed in, and no sign-in here. */
  readonly unheld: boolean
  /**
   * The account's profile has a name the strip cannot show (blank, a control character or a line break): `account` is
   * null, and no run of the program names it.
   */
  readonly nameRefused: boolean
  readonly signedIn: boolean
  /** The login the Reply CLI recorded at the sign-in. */
  readonly user: string | null
  /** The channels the Reply account does not include, by the program's own code. */
  readonly absent: readonly JasonConnectChannel[]
  /** The channels whose mailboxes or LinkedIn accounts could not be read. */
  readonly unread: readonly JasonConnectChannel[]
  /** The first connections made and not finished yet, at most twenty, each name cut to a hundred characters. */
  readonly pending: readonly JasonConnectPending[]
  /** The channels whose connections made and not finished yet could not be read. */
  readonly pendingUnread: readonly JasonConnectChannel[]
  /** How many more there were than the ones kept. */
  readonly pendingMore: number
}

/** One call of the strip: fixed when the model made it, its facts read again by Check again and after a press. */
export type JasonConnectCall = {
  /** Why the strip has no installation and no button; null when it has one. */
  readonly unset: string | null
  /** The last read; null where nothing was read. */
  readonly facts: JasonConnectFacts | null
  /** What the last press came to: a refusal, or what the person does next. */
  readonly line: string | null
  /** The LinkedIn account's name field is open. */
  readonly naming: boolean
  /** The agent of the Start card the strip was called under, by its id: every read and act is of the account it sends through. */
  readonly campaign: string | null
  /** The session ran on the computer in front of the person at the call, as far as its facts could say. */
  readonly here: boolean
}

/**
 * The strip's acts on the provider's accounts, whichever row they came from, in the engine clock's milliseconds, 0 for
 * none: when the one under way began (one at a time), and when the last one ended (every button waits a second after).
 */
export type JasonConnectActs = { readonly began: number; readonly ended: number }
// --- end of Connect strip ---

// --- Agents strip (hooks/agents.tsx, hooks/agents-core.ts) ---
/** One call of the strip, fixed when the model made it. */
export type JasonAgentsCall = {
  /** What the last press came to, where it sent nothing: the session was busy, or the engine dropped it. */
  readonly line: string | null
}

/**
 * The strip's presses, whichever row they came from, in the engine clock's milliseconds, 0 for none: when the one under
 * way began (one at a time), and the strip's moment, the later of the last press and the end of the last one sent (every
 * button waits a second after it).
 */
export type JasonAgentsPresses = { readonly began: number; readonly last: number }
// --- end of Agents strip ---

// --- Plugin strip (hooks/plugin.tsx, hooks/plugin-core.ts) ---
/** One call of the strip, fixed when the model made it. */
export type JasonPluginCall = {
  /** Whether the last Plugin card drawn before the call offered Install: only then is the button drawn. */
  readonly install: boolean
  /** The id of the plugin the sentence of a press names, read only from the card's summary as the server writes it; null draws no button. */
  readonly plugin: string | null
  /** The number of the last Plugin card's call at this call, which a press compares with the last one's now: a later card has another. */
  readonly seq: number
  /** What the last press came to, where it sent nothing: the session was busy, or the engine dropped it. */
  readonly line: string | null
}

/**
 * What the last Plugin card asked for left: whether its answer offers Install, the id of its plugin where a strip may send
 * Install for it, and its call's number.
 */
export type JasonPluginCard = { readonly install: boolean; readonly plugin: string | null; readonly seq: number }
// --- end of Plugin strip ---

// --- Card strip (hooks/card.tsx, hooks/card-core.ts) ---
/** One button of a card: its sentence's name, the agent's id or the status the sentence carries, and the button's words. */
export type JasonCardAct = { readonly name: string; readonly value: string | null; readonly words: string }

/** What the last card asked for left: which card it is, its buttons, whether more waits than it lists, its call's number, and for a Start card that number as its Go's; 0 for any other card. */
export type JasonCardLast = { readonly card: string; readonly acts: readonly JasonCardAct[]; readonly rest: boolean; readonly go: number; readonly seq: number }

/** One call of the strip, its card's buttons fixed when the model made it. */
export type JasonCardCall = {
  readonly acts: readonly JasonCardAct[]
  /** Whether more waits than its Needs you card lists, which the line over the buttons says. */
  readonly rest: boolean
  /** The number of its Start card's call, which a Go compares with the last one's; 0 for any other card. */
  readonly go: number
  /** What the last press came to, where it sent nothing. */
  readonly line: string | null
}

/** The one Go of the last Start card asked for: its call's number, and whether a press sent it. */
export type JasonCardGo = { readonly seq: number; readonly sent: boolean }
// --- end of Card strip ---

declare module 'claude-code' {
  interface PluginState {
    jason: {
      /** One member per call of the strip, by the call's tool_use_id; null where no call was recorded. */
      decideCalls: StateFamily<Shaped<JasonDecideCall | null>>
      decidePresses: Shaped<JasonPresses>
      /** One member per call of the connect strip, by the call's tool_use_id. */
      connectCalls: StateFamily<Shaped<JasonConnectCall | null>>
      /** When the act under way began and when the last one ended: one at a time, and a second's wait after each. */
      connectBusy: Shaped<JasonConnectActs>
      /** The last sentence a press told the model, so a Check again that finds the same says nothing. */
      connectTold: Shaped<string | null>
      /** One member per call of the agents strip, by the call's tool_use_id. */
      agentsCalls: StateFamily<Shaped<JasonAgentsCall | null>>
      /** The press under way and the strip's moment: one at a time, and a second's wait after each. */
      agentsPresses: Shaped<JasonAgentsPresses>
      /** One member per call of the plugin strip, by the call's tool_use_id. */
      pluginCalls: StateFamily<Shaped<JasonPluginCall | null>>
      /** The press under way and the strip's moment: one at a time, and a second's wait after each. */
      pluginPresses: Shaped<JasonAgentsPresses>
      /** What the last Plugin card call left; null before any call. */
      pluginCard: Shaped<JasonPluginCard | null>
      /** One member per call of the card strip, by the call's tool_use_id. */
      cardCalls: StateFamily<Shaped<JasonCardCall | null>>
      /** The press under way and the strip's moment: one at a time, and a second's wait after each. */
      cardPresses: Shaped<JasonAgentsPresses>
      /** How many numbers the cards' calls took, the plugin strip's and the card strip's from one count. */
      cardCount: Shaped<number>
      /** What the last card's call left; null before any call. */
      cardLast: Shaped<JasonCardLast | null>
      /** The last Start card's one Go. */
      cardGo: Shaped<JasonCardGo>
    }
  }
}
