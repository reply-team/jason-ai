// The plugin's values in $.state. The contract must be one self-contained file, so each strip owns its own region
// below: the decide strip edits only its region, the connect strip only its own.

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
  | { readonly kind: 'decided'; readonly line: string; readonly note?: string }
  | { readonly kind: 'gone'; readonly line: string; readonly note?: string }
  | { readonly kind: 'changed'; readonly note: string }
  | { readonly kind: 'held'; readonly note: string }

/**
 * The presses of the session: items with a command in flight, each block's last outcome by its slot, and the blocks
 * that stand at Desktop's question before a Reject, by slot.
 */
export type JasonPresses = {
  readonly busy: { readonly [id: string]: true }
  readonly settled: { readonly [slot: string]: JasonOutcome }
  readonly rejecting: { readonly [slot: string]: true }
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

// --- Connect strip (hooks/connect.tsx) ---
export type JasonConnectState = Record<string, never>
// --- end of Connect strip ---

declare module 'claude-code' {
  interface PluginState {
    jason: {
      /** One member per call of the strip, by the call's tool_use_id; null where no call was recorded. */
      decideCalls: StateFamily<Shaped<JasonDecideCall | null>>
      decidePresses: Shaped<JasonPresses>
      connect: Shaped<JasonConnectState>
    }
  }
}
