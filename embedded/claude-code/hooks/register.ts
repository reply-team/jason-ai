import type { Register } from 'claude-code'

import { registerConnect } from './connect'
import { registerDecide } from './decide'

// One module for the engine; each strip keeps its hooks in a file of its own. The cards themselves are pages the
// plugin's MCP server serves; this module draws only the person's own acts under them.
export const register: Register = on => {
  registerDecide(on)
  registerConnect(on)
}
