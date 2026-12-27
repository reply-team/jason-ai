import { atom, memberOf, read, update } from 'claude-code'
import type { EngineInterface, On, UiPressArgument } from 'claude-code'

import type { JasonConnectCall } from '../types'
import {
  actsFrom, actsOf, actWords, answerSentence, CHECK_READS, HERE_LINE, isBusyAt, isThisMachine, linkedInNameProblem, mayPressAfter, morePending,
  NO_BUTTONS_HERE, NO_CALL, NOT_READ, noActs, NOT_HERE, openLimitMs, pendingHint, pendingShown, pendingWords, perform, PROGRAM,
  outOfTime, readFacts, REPAIR_OR_END, sentences, shownLine, startReadLimitMs, stateLine, unlistedLines,
} from './connect-core'
import type { Act, Facts, Press, Tools } from './connect-core'
import type { RowWatch } from './agents-core'
import { closing } from './card-core'
import { cardGroupDrawn, cardGroupFixed, cardGroupPressed, cardGoStands } from './card'
import { findOnPath, launchOf, openerArgv } from './connect-launch'
import { isDecidingSurface, isLaunchedRun } from './decide-core'
import type { Environment, Platform } from './decide-core'
import { INSTALLATION_FILE, installationOf, runnerFor } from './installation'

// The connect strip: a tool the model calls right after the Start card, and under its row one line of the provider
// program's state, the connections waiting to be finished, and the person's own buttons: Sign in with Reply, Add
// Gmail, Add Outlook, Add LinkedIn, Check again. The tool only reads; a press runs in a Button's handler alone, by the
// rules of connect-core.ts, and tells the model one plain sentence where Desktop's card would have moved on. The
// buttons are for a person sitting at the computer the session runs on, since a press opens that computer's browser:
// the desktop app alone draws them, and only where the session's facts say it runs there.

/** The name the plugin registers; the model sees the tool as `mcp__jason__connect`. */
export const CONNECT = 'connect'
export const CONNECT_TOOL = 'mcp__jason__connect'

// A call stored by an earlier shape (one whose facts name no Reply account, say) reads as no call: no button.
const calls = atom({ plugin: 'jason', key: 'connectCalls' } as const, null, { shape: 'connect-call-4' })
// The act under way and the end of the last one, since connect-busy-3; a mark of an earlier shape reads as none.
const busy = atom({ plugin: 'jason', key: 'connectBusy' } as const, noActs, { shape: 'connect-busy-3' })
const told = atom({ plugin: 'jason', key: 'connectTold' } as const, null, { shape: 'connect-told-1' })

const DESCRIPTION = [
  'Call this right after show_start drew the Start card. It reads the Reply account the card\'s agent sends through, or',
  'Jason\'s default where there is none, in the Reply CLI on the computer this session runs on: whether the CLI is installed, whether that account is signed in,',
  'and the connections made and not finished yet. In Claude Code\'s',
  'desktop app, on that same computer, the person\'s own buttons then stand right under the card: Sign in with Reply,',
  'Add Gmail, Add Outlook, Add LinkedIn and Check again; a link opens in that computer\'s browser. It is read-only and',
  'signs in or connects nothing itself; never run those steps yourself. Above them stand Refresh and, where the agent can be',
  'created or started, Go, whose press sends the person\'s own go as their message. You are told in one sentence when the person',
  'signs in or checks again; call show_start again then to read the agent\'s mailboxes and LinkedIn accounts.',
  'Call it alone, never in one batch with another tool call, and let it be the turn\'s last call: a further one hides the',
  'buttons. End with a short line of text to the person.',
].join(' ')

const INPUT_SCHEMA = { type: 'object', properties: {}, additionalProperties: false } as const

type Engine = Pick<EngineInterface, 'env' | 'fs' | 'process' | 'session' | 'plugin'>

// Each variable by its literal name, so `claude plugin validate` lists every one the module reads.
export async function inert($: Pick<EngineInterface, 'env'>): Promise<boolean> {
  const [JASON_ATTEMPT_ID, JASON_CONFINED, JASON_CHAT_TURN] = await Promise.all([
    $.env.get('JASON_ATTEMPT_ID'), $.env.get('JASON_CONFINED'), $.env.get('JASON_CHAT_TURN'),
  ])
  const read = { JASON_ATTEMPT_ID, JASON_CONFINED, JASON_CHAT_TURN }
  return isLaunchedRun(Object.fromEntries(Object.entries(read).filter(([, value]) => value !== undefined)) as Environment)
}

/** Whether the session runs on the computer in front of the person, read afresh from the session's facts. */
async function onThisMachine($: Engine): Promise<boolean> {
  const [info, SSH_CONNECTION, SSH_CLIENT, SSH_TTY] = await Promise.all([
    $.session.info(), $.env.get('SSH_CONNECTION'), $.env.get('SSH_CLIENT'), $.env.get('SSH_TTY'),
  ])
  return isThisMachine(info, SSH_CONNECTION !== undefined || SSH_CLIENT !== undefined || SSH_TTY !== undefined)
}

/** The installation the plugin's file names, read afresh. */
async function installationIn($: Engine, platform: Platform | undefined) {
  const text = await $.fs.read(`${$.plugin.root}/${INSTALLATION_FILE}`).catch(() => null)
  return installationOf(text, platform)
}

/**
 * The core's tools over this machine: the PATH read through `$`, every program started by argv, never a shell, and in
 * the plugin's own folder, never the project the session stands in; `jason` is the installation's own, as the decide
 * strip runs it, read afresh from `installation.json` at each run.
 */
async function toolsOn($: Engine, platform: Platform | undefined): Promise<Tools> {
  // Windows writes these names in whatever case it likes (Path, PathExt), and Desktop reads them in any case; the engine
  // reads a name by its literal spelling, so both spellings Windows uses are read, the upper-case one first.
  const [PATH, Path, PATHEXT, PathExt, SystemRoot, SYSTEMROOT] = await Promise.all([
    $.env.get('PATH'), $.env.get('Path'), $.env.get('PATHEXT'), $.env.get('PathExt'), $.env.get('SystemRoot'), $.env.get('SYSTEMROOT'),
  ])
  const run: Tools['run'] = async (argv, timeoutMs) => {
    const ran = await $.process.run(argv, { timeoutMs, cwd: $.plugin.root })
    // A cut answer is no answer: it then reads as a print of no shape, and nothing is taken from it.
    return { exitCode: ran.exitCode, stdout: ran.isStdoutTruncated ? '' : ran.stdout, stderr: ran.stderr }
  }
  const lookup = {
    isWindows: platform === 'windows',
    path: PATH ?? Path ?? '',
    pathext: PATHEXT ?? PathExt,
    isFile: (file: string) => $.fs.stat(file).then(stat => stat.kind === 'file', () => false),
    readText: (file: string) => $.fs.read(file).then(text => text, () => null),
  }
  const jason: Tools['jason'] = async argv => {
    const installation = await installationIn($, platform)
    if (!installation.ok) throw new Error(installation.sentence)
    return runnerFor(installation, async (each, init) => {
      const ran = await $.process.run(each, { ...init, cwd: $.plugin.root })
      return { exitCode: ran.exitCode, stdout: ran.isStdoutTruncated ? '' : ran.stdout, stderr: ran.stderr }
    })(argv)
  }
  return {
    find: () => launchOf(PROGRAM, lookup),
    run,
    jason,
    open: async link => {
      const xdgOpen = platform === 'linux' ? await findOnPath('xdg-open', lookup) : null
      const argv = openerArgv(platform, SystemRoot ?? SYSTEMROOT, link, xdgOpen)
      return argv !== null && (await run(argv, openLimitMs)).exitCode === 0
    },
  }
}

/**
 * The read of the accounts at the model's call. The row is drawn once the call ends, and where it draws Go too,
 * there (`bounded`) the read is given `startReadLimitMs` in all: past it the accounts are said not read, with Check again,
 * and nothing the program answers later is written over the row. Null where the read failed whole.
 */
async function factsFor($: EngineInterface, platform: Platform | undefined, bounded: boolean, campaign: string | null): Promise<Facts | null> {
  if (!bounded) return toolsOn($, platform).then(tools => readFacts(tools, true, campaign)).catch(() => null)
  // Past the bound the read starts no further run: the one under way ends by its own limit, and what it says is let go.
  let over = false
  const until = <A extends readonly unknown[], R>(run: (...given: A) => Promise<R>) => async (...given: A): Promise<R> => {
    if (over) throw new Error('the read of the accounts is over')
    return run(...given)
  }
  const reading = toolsOn($, platform)
    .then(tools => readFacts({ ...tools, run: until(tools.run), jason: until(tools.jason) }, true, campaign))
    .catch(() => null)
  const ended = typeof AbortController === 'function' ? new AbortController() : null
  // A clock that cannot wait bounds nothing: the read's own limits then stand alone.
  const late = $.clock.sleep(startReadLimitMs, ended === null ? undefined : { signal: ended.signal })
    .then(() => outOfTime, () => new Promise<never>(() => {}))
  try {
    return await Promise.race([reading, late])
  } finally {
    over = true
    ended?.abort()
  }
}

/** The tool as register.ts registers it at the session's start. */
export const connectTool = { name: CONNECT, description: DESCRIPTION, inputSchema: INPUT_SCHEMA, isDeferred: false } as const

/** Why auto mode's classifier need not be asked about the model's call of this tool: the reason beside the allow. */
export const CONNECT_JUDGED =
  'Jason\'s connect strip only reads which Reply account the card\'s agent sends through, or Jason\'s default, and that account\'s sign-in and connections in the Reply CLI, and draws the person\'s own buttons under the card: Sign in with Reply, Add Gmail, Add Outlook, Add LinkedIn and Check again, which act only when pressed, and Go and Refresh, each of which only sends a fixed sentence as the person\'s message. It signs in and connects nothing itself.'

export const registerConnect = (on: On, rows: RowWatch): void => {
  // Auto mode's question about the model's call, answered in its classifier's place (README, "Auto mode"): the run
  // below never reads its input, and it only reads Jason's routes (`jason route list`, `jason route resolve`) and the Reply CLI (`--version`,
  // `profile list`, `auth status`, `account list`, `account pending`) and fixes what the row draws; a sign-in and a
  // connected mailbox or LinkedIn account are the person's own presses. Never in a person's place: this event is raised
  // only where the classifier would be asked, after every rule, hook and check a person may answer. An organization's
  // ceiling, or one that cannot be read, is answered by what lies beneath, and so is every call where the module
  // registers no tool. No `.catch`: a hook that fails is skipped, and the classifier decides.
  on('tool.judge', { tool: CONNECT_TOOL }, async ($, e, next) =>
    e.ceiling !== undefined || e.isCeilingUnread === true || (await inert($)) ? next(e) : { decision: 'allow', reason: CONNECT_JUDGED })

  // The model's call: the program read once, the facts kept for the row to draw. Reads only.
  on('tool.run', { tool: CONNECT_TOOL }, async ($, e) => {
    if (await inert($)) return { deny: 'The connect strip is not available in this session.' }
    const desktop = (await $.session.surfaces()).some(isDecidingSurface)
    // Kept before the accounts are read, so Go and Refresh stand whatever that read comes to.
    const also = await cardGroupFixed($, e.tool_use_id, 'start', desktop)
    const [{ platform }, here] = await Promise.all([$.session.info(), onThisMachine($)])
    const installation = await installationIn($, platform as Platform | undefined)
    let unset = installation.ok ? null : installation.sentence
    const facts = unset === null ? await factsFor($, platform as Platform | undefined, desktop && (await cardGoStands($, e.tool_use_id)), also.campaign) : null
    if (unset === null && facts === null) unset = NOT_READ
    const call: JasonConnectCall = { unset, facts, line: null, naming: false, here, campaign: also.campaign }
    await update($, memberOf(calls, { requestId: e.tool_use_id }), () => call)
    const said = answerSentence(facts, { unset, desktop, here }) + also.said
    // A program to install, update or start first, and this call to make again: never said to be the turn's last.
    if (facts !== null && ['missing', 'unrun', 'below'].includes(facts.program)) return { result: said + REPAIR_OR_END }
    const own = desktop && here && facts !== null && actsOf(facts).length > 0
    return { result: said + closing((own || also.drawn) && !also.gone) }
  }).catch(() => ({ deny: 'The connect strip could not be drawn. Ask the person to sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop’s Accounts page.' }))

  on('ui.render', { component: 'ToolUse' }, async ($, e, next) => {
    if (e.props.tool !== CONNECT_TOOL) return next(e)
    const row = await next(e)
    if ((await inert($)) || e.props.isRunning) return row
    const { Box, Text, Button, Input } = $.ui.resolve(e)
    const member = memberOf(calls, e)
    const call = await read($, member)
    // Go and Refresh, above the accounts: a sign-in redraws what stands below them and never moves Go under the pointer.
    const own = await cardGroupDrawn($, e, rows, async () => {
      const acts = actsFrom(await read($, busy))
      return Math.max(acts.began, acts.ended)
    })
    if (call === null || call.unset !== null || call.facts === null) {
      return (
        <Box flexDirection="column">
          {row}
          {own}
          <Box flexDirection="column" paddingX={1}>
            <Text dimColor>{call?.unset ?? NO_CALL}</Text>
          </Box>
        </Box>
      )
    }
    const facts = call.facts
    // Every moment the strip keeps is the engine clock's, read the same way at the draw and at a press, and the mark
    // itself always through actsFrom, by its shape: a stored value of another shape reads as no act.
    const isBusy = isBusyAt(actsFrom(await read($, busy)).began, await $.clock.now())
    const desktop = isDecidingSurface(e.surface)
    const drawsButtons = desktop && call.here

    // Everything a press stands on is read again at the press: where it came from, inert, the installation and the
    // computer the session runs on. Any of them gone, it runs nothing.
    const mayPress = async (surface: string): Promise<boolean> => {
      if (!isDecidingSurface(surface) || (await inert($))) return false
      // Go and Refresh stand above in this row, and a press there may have moved it: for a second after one, nothing here acts.
      if (await cardGroupPressed($)) return false
      const { platform } = await $.session.info()
      const installation = await installationIn($, platform as Platform | undefined)
      if (!installation.ok) {
        await update($, member, now => (now === null ? now : { ...now, unset: installation.sentence }))
        return false
      }
      return onThisMachine($)
    }

    // Whether a press now is past the wait that follows the strip's last act (connect-core.ts, mayPressAfter).
    const pastTheWait = async (): Promise<boolean> => mayPressAfter(actsFrom(await read($, busy)).ended, await $.clock.now())

    // One act at a time, whichever row it came from (setup.ts:770-781, `#acting`): a second press meanwhile is
    // refused. The mark is the moment the act began, read as free past the longest act, so a press that never reached
    // its end cannot hold the strip; whatever the act does, the strip is handed back. And for actWaitMs after an act
    // ended, a press of any button starts nothing and leaves the row as it stands: the row drawn again may hold another
    // button under the pointer, and the second click of a double click must not press it.
    const pressing = async (press: Press): Promise<void> => {
      let wasBusy = false
      let waiting = false
      const now = await $.clock.now()
      await update($, busy, stored => {
        const marks = actsFrom(stored)
        wasBusy = isBusyAt(marks.began, now)
        waiting = !wasBusy && !mayPressAfter(marks.ended, now)
        return wasBusy || waiting ? marks : { ...marks, began: now }
      })
      if (wasBusy) {
        await update($, member, held => (held === null ? held : { ...held, line: sentences.busy }))
        return
      }
      if (waiting) return
      try {
        const { platform } = await $.session.info()
        // An act is made as the Reply account the row names, read at the call or by the last read since: the account
        // the person sees above the button.
        const account = (await read($, member))?.facts?.account ?? null
        await update($, member, held => (held === null ? held : { ...held, line: null }))
        const done = await perform(await toolsOn($, platform as Platform | undefined), press, account, call.campaign)
        await update($, member, held => (held === null ? held : { ...held, facts: done.facts ?? held.facts, line: done.line, naming: false }))
        // Check again alone is told only when its sentence differs from the last one told: four presses that find the
        // same are one turn, not four. Any other act that ran (a sign-in, an add that made a link) clears the mark, so
        // the first Check again after it is always told, even where the count it says is the same.
        if (press.act !== 'check') await update($, told, () => null)
        if (done.tell !== null) {
          let fresh = press.act !== 'check'
          await update($, told, last => { fresh = fresh || last !== done.tell; return done.tell })
          if (fresh) await $.prompt.submit({ text: done.tell })
        }
      } finally {
        // The act's end, by the same clock: every button of the strip waits actWaitMs from here.
        const ended = await $.clock.now().catch(() => now)
        await update($, busy, () => ({ began: 0, ended }))
      }
    }

    const handler = (act: Act) => async (press: UiPressArgument): Promise<void> => {
      if (!(await mayPress(press.surface))) return
      if (act === 'add-linkedin') {
        // Opening the name field runs no act, but it is a press like the others: inside the wait it opens nothing.
        if (!(await pastTheWait())) return
        await update($, member, now => (now === null ? now : { ...now, naming: true, line: null }))
        return
      }
      await pressing({ act })
    }

    // The field's submit runs its act through `pressing`, which holds every act inside the wait: one rule, one place.
    const named = async (value: string, input: { surface: string }): Promise<void> => {
      if (!(await mayPress(input.surface))) return
      // The name is held to Desktop's rule before anything runs, and the field stays open to mend it.
      const problem = linkedInNameProblem(value)
      if (problem !== null) {
        await update($, member, now => (now === null ? now : { ...now, line: problem }))
        return
      }
      await pressing({ act: 'add-linkedin', name: value })
    }

    const acts = drawsButtons && !isBusy ? actsOf(facts) : []
    // No hotkey, no autoFocus and no action on any button: only a click or the person's own Enter presses it.
    const buttons = acts.length === 0 ? null : (
      <Box flexDirection="row" flexWrap="wrap" gap={1} rowGap={1}>
        {acts.map(act => act === 'sign-in'
          ? <Button key="connect:sign-in" variant="primary" onPress={handler(act)}>{actWords[act]}</Button>
          : <Button key={`connect:${act}`} onPress={handler(act)}>{actWords[act]}</Button>)}
      </Box>
    )
    // A press's line is drawn where the buttons are; elsewhere the fixed line of where to act stands alone.
    const line = drawsButtons ? shownLine(call.line, isBusy) : null
    const more = morePending(facts)

    return (
      <Box flexDirection="column">
        {row}
        {own}
        <Box flexDirection="column" paddingX={1}>
          <Text bold>{stateLine(facts)}</Text>
          {facts.notRead.includes('time') && acts.includes('check') ? <Text dimColor>{CHECK_READS}</Text> : null}
          {facts.pending.slice(0, pendingShown).map((each, place) => {
            const shown = pendingWords(each)
            return (
              <Box key={`pending:${place}`} flexDirection="row" gap={1}>
                <Text>{shown.name}</Text>
                <Text dimColor>{shown.state}</Text>
                {each.expired ? <Text dimColor>{shown.pill}</Text> : <Text color="warning">{shown.pill}</Text>}
              </Box>
            )
          })}
          {more === null ? null : <Text dimColor>{more}</Text>}
          {facts.pending.length > 0 ? <Text dimColor>{pendingHint}</Text> : null}
          {unlistedLines(facts).map((each, place) => <Text key={`unlisted:${place}`} dimColor>{each}</Text>)}
          {call.naming && drawsButtons && actsOf(facts).includes('add-linkedin') ? (
            <Input key="connect:linkedin-name" label="Name for the LinkedIn account" submitLabel="make the link" onSubmit={named} />
          ) : null}
          {isBusy ? <Text dimColor>Asking Reply…</Text> : null}
          {line === null ? null : <Text>{line}</Text>}
          {buttons}
          {drawsButtons ? <Text dimColor>{HERE_LINE}</Text> : <Text dimColor>{desktop ? NOT_HERE : NO_BUTTONS_HERE}</Text>}
        </Box>
      </Box>
    )
  })
}
