import type { Register } from 'claude-code'

import { registerNeedsYou } from './needs-you'
import { registerStart } from './start'

// One module for the engine; each card keeps its hooks in a file of its own. Each card checks
// hooks/inert.ts itself, so a session that is Jason's own work gets neither tool nor drawing from it.
export const register: Register = on => {
  registerNeedsYou(on)
  registerStart(on)
}
