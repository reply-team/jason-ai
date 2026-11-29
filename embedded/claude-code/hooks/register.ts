import type { Register } from 'claude-code'

import { connectTool, inert, registerConnect } from './connect'
import { decideTool, registerDecide } from './decide'

// One module for the engine; each strip keeps its hooks in a file of its own. The cards themselves are pages the
// plugin's MCP server serves; this module draws only the person's own acts under them.
export const register: Register = on => {
  // Both tools are registered at the session's start, not deferred, so they are listed by turn one; never in one of
  // Jason's own runs or a Desktop chat turn. The engine takes one session.start hook a module, so both stand here, each
  // on its own: a strip that cannot be registered leaves the other standing.
  on('session.start', async ($, e, next) => {
    const started = await next(e)
    if (!(await inert($))) {
      for (const tool of [decideTool, connectTool]) {
        try {
          await $.tool.register(tool)
        } catch {
          // That strip is not offered in this session; the other is.
        }
      }
    }
    return started
  })
  registerDecide(on)
  registerConnect(on)
}
