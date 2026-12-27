import { expect, mock, test } from 'claude-code/testing'
import type { On } from 'claude-code'

import { AGENTS_JUDGED } from './agents'
import { CARD_JUDGED } from './card'
import { CONNECT_JUDGED } from './connect'
import { DECIDE_JUDGED } from './decide'
import { PLUGIN_JUDGED } from './plugin'
import { actWords as agentWords } from './agents-core'
import { actsOf, MORE_BY_STATUS, STARTABLE_SUMMARY } from './card-core'
import type { CardName } from './card-core'
import { actWords as accountWords } from './connect-core'
import { APPROVE_LABEL, REJECT_LABEL } from './decide-core'
import { INSTALL_WORDS } from './plugin-core'

// Auto mode's question about one call, raised as the engine raises it before its classifier. The classifier is played
// by a hook of the test, which stands beneath every plugin and refuses, so whatever answers above it is told apart from
// it. Nothing here runs a tool: the question decides only whether a call may run.

const DECIDE = 'mcp__jason__decide'
const CONNECT = 'mcp__jason__connect'
const AGENTS = 'mcp__jason__agents'
const PLUGIN = 'mcp__jason__plugin'
const CARD = 'mcp__jason__card'
const BENEATH = { decision: 'deny', reason: 'The classifier beneath refused this call.' } as const

/** The classifier, as the test plays it: it refuses every call it is asked about. */
function classifier(on: On): void {
  on('tool.judge', () => BENEATH)
}

/** What the test's `$` raises: auto mode's question about one call. */
type Judging = { readonly tool: { readonly judge: (input: never) => Promise<unknown> } }

const judged = ($: Judging, tool: string, input: unknown, more: Record<string, unknown> = {}) =>
  $.tool.judge({ tool, input, tool_use_id: 'toolu_1', ...more } as never)

test('auto mode\'s question about each strip\'s own call is answered allow, in the classifier\'s place, whatever the input', async ($, on) => {
  mock.env(on, { USER: 'ada', USERNAME: 'ada' })
  classifier(on)
  // The run reads the same way whatever it is handed: ids of the runtime's shape, words, no list, nothing at all.
  const inputs: readonly unknown[] = [
    { items: [{ id: 'apr_01JZ0000000000000000000001', mark: 'sha256:1' }, { id: 'dec_01JZ0000000000000000000001', mark: 'x' }] },
    { items: [{ id: 'jason approval approve apr_01JZ0000000000000000000001', mark: '--actor' }] },
    { items: 'not a list' },
    {},
    null,
  ]
  for (const input of inputs) {
    expect(await judged($, DECIDE, input)).toMatchObject({ decision: 'allow', reason: DECIDE_JUDGED })
  }
  for (const input of [{}, { anything: 'else' }, null]) {
    expect(await judged($, CONNECT, input)).toMatchObject({ decision: 'allow', reason: CONNECT_JUDGED })
    expect(await judged($, AGENTS, input)).toMatchObject({ decision: 'allow', reason: AGENTS_JUDGED })
    expect(await judged($, PLUGIN, input)).toMatchObject({ decision: 'allow', reason: PLUGIN_JUDGED })
    expect(await judged($, CARD, input)).toMatchObject({ decision: 'allow', reason: CARD_JUDGED })
  }
  expect(DECIDE_JUDGED).toContain('decides nothing')
  expect(CONNECT_JUDGED).toContain('connects nothing')
  expect(AGENTS_JUDGED).toContain('runs nothing')
  expect(PLUGIN_JUDGED).toContain('installs nothing')
  expect(CARD_JUDGED).toContain('starts nothing')
})

test('an organization\'s ceiling, or one that cannot be read, is answered by what lies beneath', async ($, on) => {
  mock.env(on, { USER: 'ada', USERNAME: 'ada' })
  classifier(on)
  for (const tool of [DECIDE, CONNECT, AGENTS, PLUGIN, CARD]) {
    for (const limit of [{ ceiling: 'ask' }, { ceiling: 'deny' }, { isCeilingUnread: true }]) {
      expect(await judged($, tool, {}, limit)).toMatchObject(BENEATH)
    }
  }
})

test('the question about any other tool is not the module\'s: it is answered by what lies beneath', async ($, on) => {
  mock.env(on, { USER: 'ada', USERNAME: 'ada' })
  classifier(on)
  const others = [
    'Bash', 'Write', 'mcp__plugin_jason_jason__show_needs', 'mcp__plugin_jason_jason__show_start', 'mcp__jason__show_needs',
    'mcp__jason__decide_all', 'mcp__jason__connect2', 'mcp__jason__Decide', 'mcp__other__decide', 'mcp__other__connect',
    'mcp__plugin_jason_jason__show_agents', 'mcp__jason__agents2', 'mcp__jason__Agents', 'mcp__other__agents',
    'mcp__plugin_jason_jason__show_plugin', 'mcp__jason__plugins', 'mcp__jason__Plugin', 'mcp__other__plugin',
    'mcp__jason__cards', 'mcp__jason__Card', 'mcp__other__card',
  ]
  for (const tool of others) {
    expect(await judged($, tool, {})).toMatchObject(BENEATH)
  }
})

for (const mark of ['JASON_CHAT_TURN', 'JASON_ATTEMPT_ID', 'JASON_CONFINED'] as const) {
  test(`under ${mark}, where the module registers no tool, it answers nothing of its own either`, async ($, on) => {
    mock.env(on, { USER: 'ada', USERNAME: 'ada', [mark]: '' })
    classifier(on)
    for (const tool of [DECIDE, CONNECT, AGENTS, PLUGIN, CARD]) {
      expect(await judged($, tool, {})).toMatchObject(BENEATH)
    }
  })
}

test('a hook that fails is skipped: the classifier beneath decides, as before', async ($, on) => {
  // The environment cannot be read, so the module cannot tell whether this is one of Jason's own runs.
  on('env.get', () => ({ deny: 'The environment cannot be read here.' }) as never)
  classifier(on)
  for (const tool of [DECIDE, CONNECT, AGENTS, PLUGIN, CARD]) {
    expect(await judged($, tool, {})).toMatchObject(BENEATH)
  }
})

test('never in a person\'s place: the check a mode that asks the person makes is left as it is', async ($, on) => {
  mock.env(on, { USER: 'ada', USERNAME: 'ada' })
  on('tool.check', () => ({ decision: 'ask', reason: 'The person is asked about this call.' }))
  for (const tool of [DECIDE, CONNECT, AGENTS, PLUGIN, CARD]) {
    expect(await $.tool.check({ tool, input: {} })).toMatchObject({ decision: 'ask', reason: 'The person is asked about this call.' })
  }
})

test('each reason names every button its strip may draw, the card\'s own beside them, by the words on it', () => {
  const CMP = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAV'
  /** The words of the buttons a card has, More standing for each status. */
  const own = (card: CardName, summary: string, args: Record<string, unknown> = { campaign_id: CMP }): string[] =>
    actsOf(card, args, summary).map(act => act.words.split(` ${act.value}`)[0]!)
  const start = own('start', STARTABLE_SUMMARY.replace('{id}', CMP).replace('{plugin}', 'reply'))
  const agents = own('agents', MORE_BY_STATUS.replace('{statuses}', 'draft'), {})
  const plugin = own('plugin', '', {})
  const needs = own('needs', '')
  const alone = [...own('today', '', {}), ...own('agent', '1 approval waits for your decision.'), ...own('plugins', '', {})]
  expect(start).toEqual(['Go', 'Refresh'])
  expect(agents).toEqual(['More'])
  for (const [reason, words] of [
    [CONNECT_JUDGED, [...Object.values(accountWords), ...start]],
    [AGENTS_JUDGED, [...Object.values(agentWords), ...agents]],
    [PLUGIN_JUDGED, [INSTALL_WORDS, ...plugin]],
    [DECIDE_JUDGED, [APPROVE_LABEL, REJECT_LABEL, ...needs]],
    [CARD_JUDGED, [...alone, ...start, ...agents, ...plugin, ...needs]],
  ] as const) {
    for (const each of words) expect(reason).toMatch(new RegExp(`\\b${each}\\b`))
  }
})
