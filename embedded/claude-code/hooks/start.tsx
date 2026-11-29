import { atom, read, update } from 'claude-code'
import type { EngineInterface, On } from 'claude-code'

import type { StartChannel, StartFacts } from '../types'
import {
  belowMinimumSentence,
  channelHeadings,
  connectArguments,
  connectRefusal,
  factsText,
  finishInBrowser,
  isOpenableLink,
  linkedInNameProblem,
  notFoundSentence,
  offersAdding,
  parseReplyAuth,
  pendingArguments,
  pendingHint,
  pendingWords,
  readLink,
  readPending,
  readReplyChannel,
  replyActLimitMs,
  replyChannels,
  replyCliEnding,
  replyMinimumVersion,
  replySentences,
  signInLimitMs,
  signedInPrompt,
  stateOf,
  unlistedLines,
  versionAtLeast,
  versionIn,
  versionLimitMs,
  words,
  type ReplyProvider,
  type Tone,
} from './start-model'
import { launchOf, lookupOn, openLink, runLaunch } from './start-reply'

// The Start card: the tool mcp__jason__start, which only reads, and its card under the call's row, where the steps
// that are the person's own (signing in to Reply, adding an account) are buttons. A press runs here, in the module;
// no tool the model can call signs in or adds an account.

const TOOL = 'mcp__jason__start'

const start = atom({ plugin: 'jason', key: 'start' } as const, { facts: null, isBusy: false, line: null, isNaming: false }, { shape: 'start-1' })

type Engine = EngineInterface

const toneColor: Record<Tone, string | undefined> = { green: 'success', amber: 'warning', red: 'error', gray: undefined }

/** One read of the Reply CLI, as Desktop's Reply card reads it (desktop/src/setup.ts:701-747). */
async function readFacts($: Engine): Promise<StartFacts> {
  const none = { version: null, signedIn: false, user: null, profile: null, accounts: [], absent: [], unread: [], pending: [] }
  const lookup = await lookupOn($)
  const launch = await launchOf(lookup)
  if ('missing' in launch) return { ...none, cli: 'missing', cliLine: notFoundSentence }
  if ('refused' in launch) return { ...none, cli: 'refused', cliLine: launch.refused }
  const said = await runLaunch($, launch, ['--version'], versionLimitMs)
  // Started by its name, a CLI that cannot be started is one that is not there.
  if (said.exit === -1 && !lookup.isWindows) return { ...none, cli: 'missing', cliLine: notFoundSentence }
  const version = versionIn(said.stdout)
  const isCurrent = version !== null && versionAtLeast(version, replyMinimumVersion)
  const auth = parseReplyAuth((await runLaunch($, launch, ['auth', 'status', '--json'], replyActLimitMs)).stdout)
  const facts: StartFacts = {
    ...none,
    cli: isCurrent ? 'current' : 'below',
    cliLine: isCurrent ? null : belowMinimumSentence(replyMinimumVersion),
    version,
    signedIn: auth.signedIn,
    user: auth.user,
    profile: auth.profile,
  }
  if (!auth.signedIn || !isCurrent) return facts
  // One read per channel: without --channel a channel the plan or role lacks fails the whole command.
  for (const channel of replyChannels) {
    const listed = readReplyChannel(await runLaunch($, launch, ['account', 'list', '--channel', channel, '--json'], replyActLimitMs))
    if (listed.kind === 'listed') facts.accounts.push(...listed.accounts)
    else (listed.kind === 'absent' ? facts.absent : facts.unread).push(channel)
  }
  for (const channel of replyChannels) {
    if (facts.absent.includes(channel) || facts.unread.includes(channel)) continue
    const ending = replyCliEnding(await runLaunch($, launch, pendingArguments(channel), replyActLimitMs))
    const rows = ending.kind === 'done' ? readPending(ending.stdout) : null
    facts.pending.push(...(rows ?? []).filter(row => row.channel === channel))
  }
  return facts
}

/** What a press came to: the line the card says, whether the facts are read again, and whether the agent is told. */
type Outcome = { line: string | null; reread: boolean; isSignIn?: true }

/**
 * One press at a time (setup.ts:770-781, `#acting`): a second press meanwhile is refused. Whatever the act does, the
 * card is handed back, so a press that failed never leaves it busy.
 */
async function pressing($: Engine, act: () => Promise<Outcome>): Promise<void> {
  let wasBusy = false
  await update($, start, state => {
    wasBusy = state.isBusy
    return wasBusy ? { ...state, line: replySentences.busy } : { ...state, isBusy: true, line: null }
  })
  if (wasBusy) return
  let outcome: Outcome
  try {
    outcome = await act()
  } catch {
    outcome = { line: replySentences.unreached, reread: true }
  }
  let facts: StartFacts | undefined
  try {
    facts = outcome.reread ? await readFacts($) : undefined
  } catch {
    facts = undefined
  }
  const isSignedIn = outcome.isSignIn === true && facts?.signedIn === true
  const line = outcome.isSignIn === true && !isSignedIn ? 'Reply did not sign in.' : outcome.line
  await update($, start, state => ({ ...state, facts: facts ?? state.facts, isBusy: false, line, isNaming: false }))
  // The agent goes on (the plugin, its grant, its route) once Reply says the person is signed in.
  if (isSignedIn) await $.prompt.submit({ text: signedInPrompt })
}

/** The launch for an act, at or above the minimum (setup.ts:770-776), or the sentence it is refused with. */
async function actingLaunch($: Engine): Promise<{ file: string; prefix: string[] } | { line: string }> {
  const launch = await launchOf(await lookupOn($))
  if ('missing' in launch) return { line: notFoundSentence }
  if ('refused' in launch) return { line: launch.refused }
  const version = versionIn((await runLaunch($, launch, ['--version'], versionLimitMs)).stdout)
  if (version === null || !versionAtLeast(version, replyMinimumVersion)) return { line: belowMinimumSentence(replyMinimumVersion) }
  return launch
}

/** "Sign in with Reply" (setup.ts:939-947): the CLI opens the browser itself. */
async function signIn($: Engine): Promise<Outcome> {
  const launch = await actingLaunch($)
  if ('line' in launch) return { line: launch.line, reread: true }
  const result = await runLaunch($, launch, ['auth', 'login'], signInLimitMs)
  if (result.exit !== 0) return { line: words(result, 'Reply did not sign in.'), reread: true }
  return { line: null, reread: true, isSignIn: true }
}

/**
 * "Add Gmail", "Add Outlook", "Add LinkedIn" (setup.ts:790-826): one connect, its link checked and handed to the
 * system's opener. The link stays in this function: it reaches no state, no line, no log and no model.
 */
async function connect($: Engine, request: { channel: 'linkedin'; name: string } | { channel: 'email'; provider: ReplyProvider }): Promise<Outcome> {
  const launch = await actingLaunch($)
  if ('line' in launch) return { line: launch.line, reread: true }
  const ending = replyCliEnding(await runLaunch($, launch, connectArguments(request), replyActLimitMs))
  if (ending.kind !== 'done') {
    const refusal = connectRefusal(ending)
    return { line: refusal.refused, reread: refusal.reread }
  }
  const printed = readLink(ending.stdout)
  if (printed === null) return { line: replySentences.outcomeUnknown, reread: true }
  if (!isOpenableLink(printed.link)) return { line: replySentences.badLink, reread: true }
  if (!(await openLink($, printed.link))) return { line: replySentences.notOpened, reread: true }
  return { line: finishInBrowser, reread: false }
}

/** The LinkedIn account's name, held to Desktop's rule before anything runs (reply-accounts.ts:65-71). */
async function addLinkedIn($: Engine, value: string): Promise<void> {
  const problem = linkedInNameProblem(value)
  if (problem !== null) {
    await update($, start, state => ({ ...state, line: problem }))
    return
  }
  await pressing($, () => connect($, { channel: 'linkedin', name: value.trim() }))
}

export const registerStart = (on: On): void => {
  on('session.start', async ($, e, next) => {
    const started = await next(e)
    await $.tool.register({
      name: 'start',
      description:
        'Show the person their first steps with Jason on a card under this call: whether they are signed in to Reply, the service Jason sends through, and which mailboxes and LinkedIn accounts are connected to it, with buttons for the steps that are their own. It only reads, and answers the same facts as text. Optional: the campaign id and the plan in words (goal, audience: who Jason looks for, style).',
      inputSchema: {
        type: 'object',
        properties: {
          campaign_id: { type: 'string', description: 'The campaign the plan is for (cmp_...).' },
          goal: { type: 'string', description: "The plan's goal, in the person's words." },
          audience: { type: 'string', description: 'Who Jason looks for.' },
          style: { type: 'string', description: 'How Jason writes.' },
        },
        additionalProperties: false,
      },
      isDeferred: false,
    })
    return started
  })

  on('tool.run', { tool: TOOL }, async $ => {
    const facts = await readFacts($)
    await update($, start, state => ({ ...state, facts, line: null, isNaming: false }))
    return { result: factsText(facts) }
  })

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== TOOL) return next(e)
    const row = await next(e)
    if (e.props.isRunning) return row
    const { Box, Text, Button, Input } = $.ui.resolve(e)
    const { facts, isBusy, line, isNaming } = await read($, start)
    const isCurrent = facts?.cli === 'current'
    const offers = (channel: StartChannel) => facts !== null && !isBusy && offersAdding(facts, channel)

    const reply = facts === null ? null : (
      <Box flexDirection="column">
        {facts.cliLine === null ? null : <Text dimColor>{facts.cliLine}</Text>}
        {facts.cli === 'current' || facts.cli === 'below' ? (
          <Box flexDirection="row" gap={1}>
            {facts.signedIn ? <Text>Signed in as <Text bold>{facts.user ?? ''}</Text></Text> : <Text>Not signed in</Text>}
            {!facts.signedIn && isCurrent && !isBusy ? (
              <Button key="start:sign-in" variant="primary" onPress={() => pressing($, () => signIn($))}>Sign in with Reply</Button>
            ) : null}
          </Box>
        ) : null}
      </Box>
    )

    const accounts = facts === null || !facts.signedIn || !isCurrent ? null : (
      <Box flexDirection="column">
        {replyChannels.map(channel => {
          const members = facts.accounts.filter(each => each.channel === channel)
          const waiting = facts.pending.filter(each => each.channel === channel)
          if (members.length === 0 && waiting.length === 0) return null
          return (
            <Box flexDirection="column">
              <Text dimColor>{channelHeadings[channel]}</Text>
              {members.map(account => {
                const [said, tone] = stateOf(account)
                const color = toneColor[tone]
                return (
                  <Box flexDirection="row" gap={1}>
                    <Text bold>{account.name}</Text>
                    <Text dimColor>{account.address}</Text>
                    {color === undefined ? <Text dimColor>{said}</Text> : <Text color={color}>{said}</Text>}
                  </Box>
                )
              })}
              {waiting.map(each => {
                const shown = pendingWords(each)
                return (
                  <Box flexDirection="row" gap={1}>
                    <Text bold>{shown.name}</Text>
                    <Text dimColor>{shown.state}</Text>
                    {each.expired ? <Text dimColor>{shown.pill}</Text> : <Text color="warning">{shown.pill}</Text>}
                  </Box>
                )
              })}
              {waiting.length > 0 ? <Text dimColor>{pendingHint}</Text> : null}
            </Box>
          )
        })}
        {unlistedLines(facts).map(each => <Text dimColor>{each}</Text>)}
      </Box>
    )

    const acts = (
      <Box flexDirection="row" gap={1}>
        {offers('email') ? (
          <Button key="start:add-gmail" onPress={() => pressing($, () => connect($, { channel: 'email', provider: 'gmail' }))}>Add Gmail</Button>
        ) : null}
        {offers('email') ? (
          <Button key="start:add-outlook" onPress={() => pressing($, () => connect($, { channel: 'email', provider: 'office365' }))}>Add Outlook</Button>
        ) : null}
        {offers('linkedin') ? (
          <Button key="start:add-linkedin" onPress={() => update($, start, state => ({ ...state, isNaming: true, line: null }))}>Add LinkedIn</Button>
        ) : null}
        {isBusy ? null : <Button key="start:check" onPress={() => pressing($, async () => ({ line: null, reread: true }))}>Check again</Button>}
      </Box>
    )

    // borderStyle and backgroundColor on the Box that holds the row and the card: a mobile app then draws a card
    // under the row, not one quiet line.
    return (
      <Box flexDirection="column" borderStyle="round" backgroundColor="#1c7ed611">
        {row}
        <Box flexDirection="column" paddingX={1}>
          <Text bold>Reply</Text>
          {reply}
          {accounts}
          {isNaming && offers('linkedin') ? (
            <Input key="start:linkedin-name" label="Name for the LinkedIn account" submitLabel="make the link" onSubmit={value => addLinkedIn($, value)} />
          ) : null}
          {isBusy ? <Text dimColor>Asking Reply…</Text> : null}
          {line === null ? null : <Text>{line}</Text>}
          {acts}
        </Box>
      </Box>
    )
  })
}
