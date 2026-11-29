import type { Register } from 'claude-code'

import { isInert } from './needs-you-core'
import { registerNeedsYou } from './needs-you'
import { registerStart } from './start'

// One module for the engine; each card keeps its hooks in a file of its own.
export const register: Register = on => {
  // A launched run, a confined run or a Desktop chat turn is itself Jason's work: there this plugin
  // offers no tool, so no row of it is ever drawn and nothing can decide. Both cards register their
  // tools through $.tool.register, so refusing it here holds for both without either knowing. The
  // engine wants each variable name as a literal, so they are read one by one; the rule is isInert.
  on('tool.register', async ($, e, next) => {
    const inert = isInert({
      JASON_ATTEMPT_ID: await $.env.get('JASON_ATTEMPT_ID'),
      JASON_CONFINED: await $.env.get('JASON_CONFINED'),
      JASON_CHAT_TURN: await $.env.get('JASON_CHAT_TURN'),
    })
    return inert ? { deny: 'jason: this session is itself Jason\'s work, so the plugin offers no tool here.' } : next(e)
  })

  registerNeedsYou(on)
  registerStart(on)
}
