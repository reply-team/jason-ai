// The plugin's values in $.state. The contract must be one self-contained file, so each card owns
// its own region below: the Needs you card edits only its region, the Start card only its own.

// --- Needs you card (hooks/needs-you.tsx) ---
export type NeedsYouState = Record<string, never>
// --- end of Needs you card ---

// --- Start card (hooks/start.tsx) ---
export type StartState = Record<string, never>
// --- end of Start card ---

declare module 'claude-code' {
  interface PluginState {
    jason: {
      needsYou: Shaped<NeedsYouState>
      start: Shaped<StartState>
    }
  }
}
