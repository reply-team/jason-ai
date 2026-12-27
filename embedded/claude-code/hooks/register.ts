import type { Register } from 'claude-code'

import { agentsTool, registerAgents, watchRows } from './agents'
import { rowWatch } from './agents-core'
import { registerBridge } from './bridge'
import { cardTool, registerCard } from './card'
import { connectTool, inert, registerConnect } from './connect'
import { decideTool, registerDecide } from './decide'
import { pluginTool, registerPlugin } from './plugin'

// One module for the engine; each strip keeps its hooks in a file of its own. The cards themselves are pages the
// plugin's MCP server serves; this module draws only the person's own acts under them.
export const register: Register = on => {
  // The five tools are registered at the session's start, not deferred, so they are listed by turn one; never in one
  // of Jason's own runs or a Desktop chat turn. The engine takes one session.start hook a module, so all stand here,
  // each on its own: a strip that cannot be registered leaves the others standing.
  on('session.start', async ($, e, next) => {
    const started = await next(e)
    if (!(await inert($))) {
      for (const tool of [decideTool, connectTool, agentsTool, pluginTool, cardTool]) {
        try {
          await $.tool.register(tool)
        } catch {
          // That strip is not offered in this session; the others are.
        }
      }
    }
    return started
  })
  // The rows of the messages the plugin sends, watched once, through one hook, for the presses of the agents, plugin
  // and card strips and the composer bridge's sends alike: after any of them, the view follows the message it sent.
  const rows = rowWatch()
  watchRows(on, rows)
  registerAgents(on, rows)
  // One card has one strip: each of these draws its card's own buttons, the card strip's, in its row too.
  registerDecide(on, rows)
  registerConnect(on, rows)
  // The plugin strip: Install under the card of one plugin, where that card offers it.
  registerPlugin(on, rows)
  // The card strip: the buttons of a card that send a sentence, under a card no other strip belongs to.
  registerCard(on, rows)
  // The composer bridge: a card's closed sentence, put into the message box by the card's page, sent as the person's.
  registerBridge(on, rows)
}
