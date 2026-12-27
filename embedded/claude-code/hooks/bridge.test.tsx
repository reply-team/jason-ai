import { expect, mock, test } from 'claude-code/testing'
import type { On } from 'claude-code'

import { armedForMs, pollMs, rowWaitMs, sendGapMs, storeWaitMs, WHISPER } from './bridge-core'

// The composer bridge in the engine, with a stand-in clock and a stand-in message box. A card's page puts its sentence
// into the box with no event a plugin hears, so here the page's fill is the box changing under a read, and the person's
// own acts are the events the engine raises for them.

const TODAY_TOOL = 'mcp__plugin_jason_jason__show_today'
const CARD_TOOLS = ['show_today', 'show_agent', 'show_agents', 'show_needs', 'show_start', 'show_plugins', 'show_plugin'].map(name => `mcp__plugin_jason_jason__${name}`)
const CMP = 'cmp_01ARZ3NDEKTSV4RRFFQ69G5FAV'
const OPEN = 'Show the approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV in the Needs you card.'
const OPEN_THIRD = 'Show the approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAX in the Needs you card.'
const OPEN_QUESTION = 'Show the question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV in the Needs you card.'
const OPEN_LAST = 'Show the question dec_01ARZ3NDEKTSV4RRFFQ69G5FAW in the Needs you card.'

type Surface = 'terminal' | 'desktop' | 'vscode' | 'mobile'
type Setting = {
  env?: Record<string, string>
  surfaces?: readonly Surface[]
  /** The box refuses every fill, as under a dialog. */
  refuseFill?: boolean
  /** What the engine answers a submit with: entered, or dropped with this reason. */
  drop?: string
  /** A submit waits until this settles. */
  hold?: Promise<void>
  /** Runs inside the engine's handling of a submit, once it is taken and before it answers. */
  duringSubmit?: (text: string) => Promise<void>
  /** Runs inside the engine's handling of a key, before the edit settles: the box already shows it. */
  duringEdit?: (after: string) => Promise<void>
  /** Runs inside a fill, once the box holds its text and before the fill answers. */
  duringFill?: (text: string) => Promise<void>
  /**
   * No app answers the fill that empties the box: the text landed in it, or it did not. The kit strips the cause a hook
   * answers with, so the refusal reaches the plugin with none, as a hook's own refusal does.
   */
  unanswered?: 'landed' | 'not landed'
  /** What the cards' tools answer: an error, or a hook's refusal; answered by default. */
  cardAnswer?: 'error' | 'deny'
  /** The session's state as the engine reports it; none said by default, which counts as idle. */
  status?: 'busy' | 'waiting' | 'idle'
  /** The session's state cannot be read. */
  infoFails?: true
  /** Runs inside a card's tool, before it answers. */
  duringCard?: () => Promise<void>
  /** Runs inside the engine's answer of the session's surfaces. */
  duringSurfaces?: () => Promise<void>
  /** Runs inside a read of the box, before it answers. */
  duringRead?: () => Promise<void>
  /** What the plugin's own store holds at the start: the stamps an earlier session kept. */
  stored?: Readonly<Record<string, unknown>>
  /**
   * The plugin's own store fails: every call throws, every call is refused, or no call ever answers while the test runs
   * (each is let go, answering nothing, when the test calls `release`).
   */
  storeFails?: 'throws' | 'refuses' | 'silent'
  /** Only the store's writes fail, by throwing. */
  storeWritesFail?: true
  /** Runs inside a versioned read of the store, once it has its answer and before it gives it: another session's write. */
  duringStoreRead?: () => void
  /** Runs before the clock answers a read of the time. */
  beforeNow?: () => Promise<void>
  /** What a card's tool answers with where it answers: a plain text by default. */
  cardResult?: unknown
  /** The box holds a fill's text otherwise than it was given, as an engine drops what it does not draw. */
  landsAs?: (text: string) => string
}

// The kit stamps `wait` false on every plugin's submit and never shows `consent`, so the call's own arguments are held
// by a guard of the C# tests that reads the call site: the text and `asUser` alone.
type Submitted = { text: string; asUser: boolean; context?: readonly string[] }

function setUp(on: On, setting: Setting = {}) {
  const variables: Record<string, string> = setting.env ?? { USER: 'robin', PATH: '/usr/bin' }
  on('env.get', (_, e) => ({ value: variables[e.name] }) as never)
  // A clock that is slow to answer stands alone, still at its first moment: it reads the time, and holds no wait.
  const beforeNow = setting.beforeNow
  const clock = beforeNow === undefined ? mock.clock(on, { now: 1_000_000 }) : ({ now: () => 1_000_000 } as ReturnType<typeof mock.clock>)
  if (beforeNow !== undefined)
    on('clock.now', async () => {
      await beforeNow()
      return { value: 1_000_000 } as never
    })
  // The plugin's own store, in memory, each key with a version as the engine keeps one: what a test reads back is what
  // the plugin set. A write under a version the key no longer stands at is not made.
  const store: Record<string, unknown> = { ...setting.stored }
  const versions: Record<string, number> = Object.fromEntries(Object.keys(store).map(key => [key, 1]))
  const storeCalls = { gets: 0, sets: 0 }
  let release = (): void => {}
  const silence = new Promise<void>(resolve => { release = resolve })
  /** Another session's write: the key holds `value` at a new version. */
  const write = (key: string, value: unknown): void => {
    store[key] = value
    versions[key] = (versions[key] ?? 0) + 1
  }
  const failing = async (): Promise<{ deny: string } | null> => {
    if (setting.storeFails === 'throws') throw new Error('the store is locked')
    if (setting.storeFails === 'refuses') return { deny: 'the store is locked' }
    if (setting.storeFails === 'silent') {
      await silence
      return { deny: 'let go' }
    }
    return null
  }
  on('store.get', async (_, e) => {
    storeCalls.gets++
    const failed = await failing()
    if (failed !== null) return failed as never
    const value = store[e.key]
    const version = versions[e.key] ?? 0
    if (e.isVersioned === true) setting.duringStoreRead?.()
    return (e.isVersioned === true ? { value, version } : { value }) as never
  })
  on('store.set', async (_, e) => {
    storeCalls.sets++
    const failed = await failing()
    if (failed !== null) return failed as never
    if (setting.storeWritesFail === true) throw new Error('the store is locked')
    const version = versions[e.key] ?? 0
    if (e.ifVersion !== undefined && e.ifVersion !== version) return { value: { isSet: false, version } } as never
    write(e.key, JSON.parse(JSON.stringify(e.value)) as unknown)
    return { value: e.ifVersion === undefined ? undefined : { isSet: true, version: versions[e.key] } } as never
  })
  on('session.surfaces', async () => {
    if (setting.duringSurfaces !== undefined) await setting.duringSurfaces()
    return { value: setting.surfaces ?? ['desktop'] }
  })
  const session: { status: Setting['status'] } = { status: setting.status }
  on('session.info', () => {
    if (setting.infoFails === true) throw new Error('no state')
    return { value: { platform: 'linux', ...(session.status === undefined ? {} : { state: { status: session.status } }) } as never }
  })
  const box = { text: '' }
  /**
   * Faults a test turns on and off as it runs: the box refuses a fill of any text but the empty one; it takes one, but
   * no app answers; a read rejects.
   */
  const faults = { refuseText: false, landsUnanswered: false, rejectReads: false }
  let reads = 0
  on('prompt.read', async () => {
    reads++
    if (faults.rejectReads) throw new Error('the box cannot be read')
    const text = box.text
    if (setting.duringRead !== undefined) await setting.duringRead()
    return { value: { text, cursor: text.length } } as never
  })
  // A fill answers as the engine does: whether the box took the text, and the box afterwards, its text and caret; a
  // refused one answers the draft unchanged, even where no app answered and the text landed all the same.
  const fills: string[] = []
  const carets: (number | undefined)[] = []
  on('prompt.fill', async (_, e) => {
    fills.push(e.text)
    carets.push(e.cursor)
    const unchanged = { text: box.text, cursor: box.text.length }
    if (setting.refuseFill === true || (faults.refuseText && e.text !== '')) return { isFilled: false, refusal: 'dialog', ...unchanged } as never
    if (setting.unanswered !== undefined && e.text === '') {
      if (setting.unanswered === 'landed') box.text = ''
      return { isFilled: false, refusal: 'unanswered', ...unchanged } as never
    }
    if (faults.landsUnanswered && e.text !== '') {
      box.text = e.text
      return { isFilled: false, refusal: 'unanswered', ...unchanged } as never
    }
    const text = e.text === '' || setting.landsAs === undefined ? e.text : setting.landsAs(e.text)
    box.text = e.mode === 'append' ? box.text + text : text
    if (setting.duringFill !== undefined) await setting.duringFill(e.text)
    return { isFilled: true, text: box.text, cursor: Math.min(e.cursor ?? box.text.length, box.text.length) } as never
  })
  const submitted: Submitted[] = []
  on('prompt.submit', async (_, e) => {
    const origin = e.origin as { kind?: string; name?: string; asUser?: boolean }
    submitted.push({
      text: e.text,
      asUser: origin.kind === 'plugin' && origin.name === 'jason' && origin.asUser === true,
      ...(e.context === undefined ? {} : { context: e.context }),
    })
    if (setting.hold !== undefined) await setting.hold
    if (setting.duringSubmit !== undefined) await setting.duringSubmit(e.text)
    return (setting.drop === undefined ? { text: e.text } : { drop: setting.drop }) as never
  })
  const answer = setting.cardAnswer === 'error'
    ? { isError: true, result: 'Jason\'s runtime is not running.', text: 'Jason\'s runtime is not running.' }
    : setting.cardAnswer === 'deny' ? { deny: 'a hook refused the card' } : { result: setting.cardResult ?? 'the card' }
  for (const tool of [...CARD_TOOLS, 'mcp__jason__show_today', 'mcp__other__show_today', 'mcp__plugin_jason_jason__show_todays'])
    on('tool.call', { tool } as never, async () => {
      if (setting.duringCard !== undefined) await setting.duringCard()
      return answer as never
    })
  on('prompt.change', (_, e) => ({ text: e.text }))
  on('prompt.edit', async (_, e) => {
    const text = e.text.slice(0, e.start) + e.inputText + e.text.slice(e.end)
    if (setting.duringEdit !== undefined) await setting.duringEdit(text)
    return { text, cursor: e.start + e.inputText.length }
  })
  const ran: unknown[] = []
  on('process.run', (_, e) => { ran.push(e.argv); return { deny: 'nothing is started by the bridge' } })
  const logged: { text: string; to: string }[] = []
  on('ui.log', (_, e) => { logged.push({ text: e.text, to: e.to }); return { value: undefined } as never })
  on('session.end', () => ({ sessionId: 'the session' }) as never)
  on('session.stop', (_, e) => ({ isTurnRunning: e.isTurnRunning }))
  /** A sentence as the card's page puts it into the box on a press now: with the stamp of the clock's moment after it. */
  const press = (sentence: string): string => `${sentence} ~${clock.now().toString(36).padStart(8, '0')}`
  return {
    clock, box, fills, carets, faults, submitted, ran, logged, session, press, store, write, storeCalls, release, reads: () => reads,
  }
}

const card = (
  $: { tool: { call: (input: never) => Promise<unknown> } },
  tool = TODAY_TOOL,
  id = 'toolu_1',
): Promise<unknown> => $.tool.call({ tool, tool_use_id: id, input: {} } as never)

/** The Start card's call, with the agent it names, as the model passes its arguments, or none. */
const startCard = (
  $: { tool: { call: (input: never) => Promise<unknown> } },
  id: string,
  campaignId?: string,
): Promise<unknown> =>
  $.tool.call({ tool: 'mcp__plugin_jason_jason__show_start', tool_use_id: id, who: 'CFOs', ...(campaignId === undefined ? {} : { campaign_id: campaignId }) } as never)

/** The person's Stop, as the engine raises it. */
const stopPressed = ($: { session: unknown }, isTurnRunning = true): Promise<unknown> =>
  ($.session as { stop: (e: unknown) => Promise<unknown> }).stop({ isTurnRunning, source: 'user', via: 'client' })

// The engine raises the box's two events for the person's acts; the test's `$` raises them as the engine does, though
// its declared shape lists neither.
type Raises = { prompt: { edit: (e: unknown) => Promise<unknown>; change: (e: unknown) => Promise<unknown> } }

/** The person's own edit of the box: `input` put in place of `before`'s characters from `start` to `end`. */
const edited = ($: unknown, before: string, start: number, end: number, input: string) =>
  ($ as Raises).prompt.edit({ origin: { kind: 'composer' }, text: before, cursor: end, start, end, inputText: input })

/** The person's own key: one character typed at the end of the box. */
const typed = ($: unknown, before: string, key: string) => edited($, before, before.length, before.length, key)

/** A change of the box the engine reports, by the kind it stamps. */
const changed = ($: unknown, text: string, kind: string) =>
  ($ as Raises).prompt.change({ text, cursor: text.length, origin: kind === 'plugin' ? { kind, name: 'other' } : { kind } })

test('after a card\'s call on the desktop app, a fill of exactly one sentence is emptied and sent as the person\'s own words', async ($, on) => {
  const { clock, box, fills, submitted, ran, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  // The first read finds it; the second, finding the same with no event between, sends it.
  await clock.advance(pollMs)
  expect(submitted).toEqual([])
  await clock.advance(pollMs)
  expect(fills).toEqual([''])
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  expect(box.text).toBe('')
  // Read again and again, nothing more is sent.
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(ran).toEqual([])
})

test('each of the seven cards\' tools arms it, and one sentence is sent for each card\'s call', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  for (const [place, tool] of CARD_TOOLS.entries()) {
    await card($, tool, `toolu_${place}`)
  }
  box.text = press(OPEN_LAST)
  await clock.advance(2 * pollMs)
  await card($, 'mcp__plugin_jason_jason__show_agents', 'toolu_7')
  box.text = press(OPEN_OTHER)
  await clock.advance(sendGapMs + 2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN_LAST, OPEN_OTHER])
})

test('no other tool arms it, and while disarmed no timer runs and the box is never read', async ($, on) => {
  const { clock, box, submitted, reads, press } = setUp(on)
  for (const tool of ['mcp__jason__show_today', 'mcp__other__show_today', 'mcp__plugin_jason_jason__show_todays']) {
    await card($, tool)
  }
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(reads()).toBe(0)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

for (const surface of ['terminal', 'vscode', 'mobile'] as const) {
  test(`on ${surface} a card's call arms nothing`, async ($, on) => {
    const { clock, box, submitted, reads, press } = setUp(on, { surfaces: [surface] })
    await card($)
    box.text = press(OPEN)
    await clock.advance(10 * pollMs)
    expect(reads()).toBe(0)
    expect(submitted).toEqual([])
  })
}

for (const mark of ['JASON_CHAT_TURN', 'JASON_ATTEMPT_ID', 'JASON_CONFINED'] as const) {
  test(`under ${mark} a card's call arms nothing`, async ($, on) => {
    const { clock, box, submitted, reads, press } = setUp(on, { env: { USER: 'robin', [mark]: '1' } })
    await card($)
    box.text = press(OPEN)
    await clock.advance(10 * pollMs)
    expect(reads()).toBe(0)
    expect(submitted).toEqual([])
  })
}

// Its fake clock walks about twenty minutes, which a hosted CI runner takes longer than the default five seconds to do.
test('ten minutes after the last card\'s call it disarms, a send not extending them: the timer is cancelled, and a fill after it is left in the box', { timeoutMs: 30_000 }, async ($, on) => {
  const { clock, box, submitted, reads, press } = setUp(on)
  await card($)
  await clock.advance(armedForMs - pollMs)
  await card($, TODAY_TOOL, 'toolu_2')
  await clock.advance(armedForMs - 4 * pollMs)
  box.text = press(OPEN_QUESTION)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN_QUESTION])
  // Ten minutes from the last card's call, not from the send, it disarms.
  await clock.advance(2 * pollMs)
  const after = reads()
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(20 * pollMs)
  expect(reads()).toBe(after)
  expect(submitted).toHaveLength(1)
  expect(box.text).toBe(filled)
  // A card's call arms it again, and the sentence already standing in the box is still not sent.
  await card($, TODAY_TOOL, 'toolu_3')
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  box.text = press(OPEN_QUESTION)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN_QUESTION, OPEN_QUESTION])
})

test('a sentence a strip sends is never sent from the box, a Go after a Start card among them', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  for (const sentence of ['Go: create this agent as proposed.', 'Show the Today card again.', 'Show the Needs you card.', 'Show the Plugins card.']) {
    await card($, 'mcp__plugin_jason_jason__show_start', `toolu_${sentence.length}`)
    const filled = press(sentence)
    box.text = filled
    await clock.advance(sendGapMs + 5 * pollMs)
    expect(box.text).toBe(filled)
  }
  expect(submitted).toEqual([])
})

test('Install is never sent from the box, after a Plugin card that offers it as after any card: the plugin strip sends it', async ($, on) => {
  const INSTALL = 'Install the plugin telegram.'
  const setting: { cardResult?: unknown } = {}
  const { clock, box, submitted, press } = setUp(on, setting)
  await card($)
  box.text = press(INSTALL)
  await clock.advance(5 * pollMs)
  setting.cardResult = {
    structuredContent: {
      card: 'plugin',
      id: 'telegram',
      plugin: { id: 'telegram', state: 'ready', official: true, install_command: 'jason plugin install telegram' },
      placed: false,
    },
  }
  await card($, 'mcp__plugin_jason_jason__show_plugin', 'toolu_2')
  box.text = press(INSTALL)
  await clock.advance(5 * pollMs)
  expect(submitted).toEqual([])
})

test('a sentence standing in the box when a card is called is not sent', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  const filled = press(OPEN)
  box.text = filled
  await card($)
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

test('a sentence with no stamp is left alone with anything around it, a draft with one inside it included', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on)
  await card($)
  for (const text of ['hello', `Please. ${OPEN}`, `${OPEN} `, ` ${OPEN_THIRD}`, `${OPEN}\n`]) {
    box.text = text
    await clock.advance(pollMs)
  }
  expect(fills).toEqual([])
  expect(submitted).toEqual([])
})

test('at most one bridged send a second', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  await card($, TODAY_TOOL, 'toolu_2')
  box.text = press(OPEN_QUESTION)
  await clock.advance(pollMs)
  await clock.advance(pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  await clock.advance(sendGapMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN, OPEN_QUESTION])
})

test('where the box refuses to be emptied, nothing is sent and the sentence stays for the person\'s Enter', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on, { refuseFill: true })
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(fills).toEqual([''])
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

test('a send the engine dropped puts the sentence back, and it is not sent again from there', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on, { drop: 'a Stop stands' })
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(fills).toEqual(['', OPEN])
  expect(box.text).toBe(OPEN)
  await clock.advance(20 * pollMs)
  expect(submitted).toHaveLength(1)
})

test('a failed send puts nothing back over what the person typed meanwhile', async ($, on) => {
  let release = (): void => {}
  const hold = new Promise<void>(resolve => { release = resolve })
  const { clock, box, fills, submitted, press } = setUp(on, { drop: 'a host\'s limit', hold })
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toHaveLength(1)
  box.text = 'h'
  await typed($, '', 'h')
  release()
  await clock.advance(pollMs)
  expect(fills).toEqual([''])
  expect(box.text).toBe('h')
})

test('a put-back is accounted before its fill: reads made while it lands send nothing again', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on, {
    drop: 'a Stop stands',
    duringFill: async text => {
      // Past the second that holds a send, read after read.
      if (text === OPEN) for (let at = 0; at < 3 + sendGapMs / pollMs; at++) await clock.advance(pollMs)
    },
  })
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  await clock.advance(20 * pollMs)
  expect(fills).toEqual(['', OPEN])
  expect(submitted).toHaveLength(1)
  expect(box.text).toBe(OPEN)
})

test('an emptying fill no app answered: a box it emptied gets the sentence back, unsent; one it did not keeps it', async ($, on) => {
  const landed = setUp(on, { unanswered: 'landed' })
  await card($)
  landed.box.text = landed.press(OPEN)
  await landed.clock.advance(20 * pollMs)
  expect(landed.submitted).toEqual([])
  expect(landed.fills).toEqual(['', OPEN])
  expect(landed.box.text).toBe(OPEN)
})

test('an emptying fill no app answered and that did not land leaves the sentence where it is, unsent', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on, { unanswered: 'not landed' })
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(20 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([''])
  expect(box.text).toBe(filled)
})

for (const cardAnswer of ['error', 'deny'] as const) {
  test(`a card's call that ended in ${cardAnswer === 'error' ? 'an error' : 'a refusal'} arms nothing`, async ($, on) => {
    const { clock, box, submitted, reads, press } = setUp(on, { cardAnswer })
    await card($)
    box.text = press(OPEN)
    await clock.advance(10 * pollMs)
    expect(reads()).toBe(0)
    expect(submitted).toEqual([])
  })
}

test('a sentence recalled from history is not sent', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await changed($, filled, 'history')
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

test('a fill the engine reports only after one read found it is not sent: two reads with no event between are needed', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(pollMs)
  await changed($, filled, 'history')
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

test('a key is accounted before the engine settles it: reads made while it settles send nothing', async ($, on) => {
  let reading: Promise<void> = Promise.resolve()
  const { clock, box, submitted, reads, press } = setUp(on, {
    // The engine gives a hook 50 milliseconds of real time, this stand-in's among them, and skips one that takes longer:
    // so the key settles once the two reads are done, or after 20 milliseconds on a machine too busy for them.
    duringEdit: async after => {
      box.text = after
      reading = clock.advance(2 * pollMs)
      await Promise.race([reading, new Promise(resolve => setTimeout(resolve, 20))])
    },
  })
  await card($)
  const before = reads()
  // The text the key completes is a press as the bridge sends one, its stamp fresh: only the key's account holds it back.
  const typedPress = press(OPEN)
  await typed($, typedPress.slice(0, -1), typedPress.slice(-1))
  await reading
  expect(reads()).toBeGreaterThan(before + 1)
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(typedPress)
})

test('a box the person typed into is not sent, even where it comes to read exactly a sentence', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  for (let at = 0; at < OPEN.length; at++) {
    await typed($, OPEN.slice(0, at), OPEN[at]!)
    box.text = OPEN.slice(0, at + 1)
    await clock.advance(pollMs)
  }
  expect(submitted).toEqual([])
  // A fill the page made, where the person typed before the bridge read it, is left alone too.
  const filled = press(OPEN_QUESTION)
  box.text = filled
  await typed($, filled, 'x')
  await edited($, `${filled}x`, filled.length, filled.length + 1, '')
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
})

test('an undo, a draft the engine put back, another plugin\'s fill, an app\'s composer and a kind not known yet are not sent', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  const texts: Record<string, string> = { undo: OPEN, engine: OPEN_QUESTION, plugin: OPEN_LAST, app: OPEN_OTHER, later: OPEN_THIRD }
  for (const kind of ['undo', 'engine', 'plugin', 'app', 'later']) {
    box.text = texts[kind]!
    await changed($, box.text, kind)
    await clock.advance(5 * pollMs)
  }
  expect(submitted).toEqual([])
})

test('one sentence for each card\'s call: the same sentence filled again is left for the person\'s Enter until a further card\'s call', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  // Filled again a second later, as an app might put a sentence back, or by a second press: never sent again.
  const again = press(OPEN)
  box.text = again
  await clock.advance(sendGapMs + 20 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(fills).toEqual([''])
  expect(box.text).toBe(again)
  // A further card's call: what stands in the box stays the person's; a fresh fill after it is sent.
  await card($, TODAY_TOOL, 'toolu_2')
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  box.text = press(OPEN_LAST)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN, OPEN_LAST])
})

test('a Stop ends sends at once: a fill after it is left in the box, and a card\'s call arms them anew', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on)
  await card($)
  await clock.advance(pollMs)
  await stopPressed($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(20 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(filled)
  await card($, TODAY_TOOL, 'toolu_2')
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  box.text = press(OPEN_LAST)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN_LAST])
})

test('a Stop that comes while the box is being emptied sends nothing, and the sentence goes back into the box', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on, {
    duringFill: async text => {
      if (text === '') await stopPressed($, false)
    },
  })
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual(['', OPEN])
  expect(box.text).toBe(OPEN)
})

test('the session\'s end disarms too: after a /clear nothing is read or sent', async ($, on) => {
  const { clock, box, submitted, reads, press } = setUp(on)
  await card($)
  await clock.advance(pollMs)
  await $.session.end({ reason: 'clear' } as never)
  const after = reads()
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(20 * pollMs)
  expect(reads()).toBe(after)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

// The person's draft on a sent press, and the log: one fixed line for each outcome, every line led by one prefix, with no
// text of the box in any; a sentence is named by its form, with its id where it carries one.

/** The lines the bridge logged, each with where it went. */
const lines = (logged: readonly { text: string; to: string }[]): string[] => {
  for (const each of logged) expect(each.to).toBe('debug')
  return logged.map(each => each.text)
}

test('a fill that replaced the person\'s draft is sent, and the draft is put back after the send', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  expect(fills).toEqual(['', 'half a thought'])
  expect(box.text).toBe('half a thought')
  // The draft put back is the person's again: never sent, never taken again.
  await clock.advance(sendGapMs + 10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(fills).toHaveLength(2)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: put back the draft a card sentence replaced.',
  ])
})

test('a draft the person typed, then replaced by a fill, is put back too', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  await typed($, '', 'h')
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(box.text).toBe('h')
})

test('the draft is not put back over what the person typed while the send entered', async ($, on) => {
  let release = (): void => {}
  const hold = new Promise<void>(resolve => { release = resolve })
  const { clock, box, fills, submitted, logged, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toHaveLength(1)
  box.text = 'n'
  await typed($, '', 'n')
  release()
  await clock.advance(pollMs)
  expect(fills).toEqual([''])
  expect(box.text).toBe('n')
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put back the draft a card sentence replaced: the box was not empty.',
  ])
})

test('a bare sentence appended to the person\'s draft is not sent: the box is left alone, the separator logged by its codes', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($)
  box.text = 'Dear team'
  await clock.advance(pollMs)
  box.text = `Dear team\n\n${OPEN}`
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(`Dear team\n\n${OPEN}`)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: saw a card sentence appended to a draft and did not send it; separator codes: 10 10.',
  ])
})

test('a sentence of a spent card\'s call is logged once, and not sent', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  box.text = press(OPEN_QUESTION)
  await clock.advance(sendGapMs + 5 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not send open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV: its card\'s call already had its sentence.',
  ])
})

test('a sentence an event put in the box is logged with that event, and the bridge\'s own fills are not', async ($, on) => {
  const { clock, box, logged, press } = setUp(on)
  await card($)
  for (const kind of ['history', 'engine', 'app', 'plugin', 'later']) {
    box.text = press(OPEN)
    await changed($, OPEN, kind)
    await clock.advance(pollMs)
  }
  await typed($, OPEN.slice(0, -1), '.')
  await ($ as Raises).prompt.change({ text: OPEN_QUESTION, cursor: OPEN_QUESTION.length, origin: { kind: 'plugin', name: 'jason' } })
  // Text that is no sentence is no line.
  await changed($, 'hello', 'history')
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: an event changed the box (history).',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: an event changed the box (engine).',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: an event changed the box (app).',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: an event changed the box (other plugin).',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: an event changed the box (unknown).',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: an event changed the box (edit).',
  ])
})

test('while disarmed an event logs nothing', async ($, on) => {
  const { logged, press } = setUp(on)
  await changed($, OPEN, 'history')
  expect(logged).toEqual([])
})

// Its fake clock walks about twenty minutes, which takes about half the default five seconds on a hosted CI runner, too
// close to the limit to leave.
test('disarming is logged with why, ten minutes or the session\'s end, and a Stop ending sends once; a Stop after it logs nothing', { timeoutMs: 30_000 }, async ($, on) => {
  const { clock, logged, press } = setUp(on)
  await card($)
  await clock.advance(armedForMs + pollMs)
  await card($, TODAY_TOOL, 'toolu_2')
  await stopPressed($)
  await stopPressed($)
  await clock.advance(armedForMs + pollMs)
  await stopPressed($)
  await card($, TODAY_TOOL, 'toolu_3')
  await $.session.end({ reason: 'clear' } as never)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: disarmed (ten minutes).',
    'jason bridge: armed by show_today.',
    'jason bridge: sends ended (stop); whispers are still taken out until the ten minutes are over.',
    'jason bridge: disarmed (ten minutes).',
    'jason bridge: armed by show_today.',
    'jason bridge: disarmed (end).',
  ])
})

test('a read under way when the session ends logs the end alone, not ten minutes', async ($, on) => {
  let ending = false
  const { clock, logged, press } = setUp(on, {
    duringRead: async () => {
      if (!ending) return
      ending = false
      await $.session.end({ reason: 'clear' } as never)
    },
  })
  await card($)
  ending = true
  await clock.advance(pollMs)
  await clock.advance(10 * pollMs)
  expect(lines(logged)).toEqual(['jason bridge: armed by show_today.', 'jason bridge: disarmed (end).'])
})

for (const during of ['duringCard', 'duringSurfaces'] as const) {
  test(`a Stop that comes while a card's call is being armed (${during}) arms nothing`, async ($, on) => {
    const { clock, box, submitted, logged, reads, press } = setUp(on, { [during]: async () => void (await stopPressed($)) })
    await card($)
    // No timer runs: the box is read no more after the call.
    const after = reads()
    box.text = press(OPEN)
    await clock.advance(10 * pollMs)
    expect(reads()).toBe(after)
    expect(submitted).toEqual([])
    expect(logged).toEqual([])
  })
}

// A sentence the bridge would send waits in the box while the agent is working, and is sent when the session is idle;
// a Stop meanwhile leaves it there, never sent, so the engine holds nothing of the bridge's.

test('while the agent is working a sentence waits in the box, unsent, and the first idle read sends it', async ($, on) => {
  const { clock, box, fills, submitted, session, logged, press } = setUp(on, { status: 'busy' })
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(filled)
  session.status = 'waiting'
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  session.status = 'idle'
  await clock.advance(pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  expect(fills).toEqual([''])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: left open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV in the box until the session is idle.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
  ])
})

test('a Stop while a sentence waits for idle leaves it in the box, never sent', async ($, on) => {
  const { clock, box, fills, submitted, session, press } = setUp(on, { status: 'busy' })
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(10 * pollMs)
  await stopPressed($)
  session.status = 'idle'
  await clock.advance(20 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(filled)
})

test('a session whose state cannot be read sends nothing: the sentence stays for the person\'s Enter', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on, { infoFails: true })
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
})

test('a refused emptying, a send that did not enter and what was put back are logged', async ($, on) => {
  const refused = setUp(on, { refuseFill: true })
  await card($)
  refused.box.text = refused.press(OPEN)
  await refused.clock.advance(2 * pollMs)
  expect(lines(refused.logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: the box refused to be emptied for open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV back: the box was not empty.',
  ])
})

test('a send that did not enter is logged, and the sentence put back', async ($, on) => {
  const { clock, box, logged, press } = setUp(on, { drop: 'a Stop stands' })
  await startCard($, 'toolu_1', CMP)
  box.text = press(OPEN_THIRD)
  await clock.advance(2 * pollMs)
  expect(box.text).toBe(OPEN_THIRD)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_start.',
    `jason bridge: the send of open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAX did not enter.`,
    `jason bridge: put open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAX back into the empty box.`,
  ])
})

// The whisper, with its switch off: the bridge does nothing with one. The kit loads the plugin as it is built, so with
// the switch on, as in this release, this stands registered under no test; the pure core and a test of the UI hold both
// halves inert when it is off.
const whisperOff: typeof test = WHISPER ? ((() => undefined) as unknown as typeof test) : test

whisperOff('with the whisper switched off, a whisper in the box is left as it is, never sent, and the next prompt is told nothing', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($, 'mcp__plugin_jason_jason__show_agents')
  for (const text of [`The card shows the Agent report of the agent ${CMP}.`, 'The card shows the list of agents.']) {
    box.text = text
    await clock.advance(10 * pollMs)
    expect(box.text).toBe(text)
  }
  expect(fills).toEqual([])
  expect(lines(logged)).toEqual(['jason bridge: armed by show_agents.'])
  box.text = ''
  await $.prompt.submit({ text: 'what now?', origin: { kind: 'composer' }, wait: false } as never)
  expect(submitted).toEqual([{ text: 'what now?', asUser: false }])
})

// The whisper: the view the Agents card moved to on a press, said into the box by the page. Taken out and never sent;
// kept, and handed to the model with the person's next prompt. These run with the switch on, as in this release: the kit
// loads the plugin as it is built, so were the switch off they would stand registered under no test.
const whispering: typeof test = WHISPER ? test : ((() => undefined) as unknown as typeof test)

const AGENTS_TOOL = 'mcp__plugin_jason_jason__show_agents'
const AGENT_TOOL = 'mcp__plugin_jason_jason__show_agent'
const REPORT = `The card shows the Agent report of the agent ${CMP}.`
const LIST = 'The card shows the list of agents.'
const TOLD_REPORT = `The Agents card in this conversation shows the Agent report of the agent ${CMP}.`
const TOLD_LIST = 'The Agents card in this conversation shows the list of agents.'

/** A prompt the person typed and sent with Enter, as the engine raises it. */
const sent = ($: { prompt: { submit: (input: never) => Promise<unknown> } }, text: string) =>
  $.prompt.submit({ text, origin: { kind: 'composer' }, wait: false } as never)

whispering('a whisper alone in the box is emptied and never sent', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = REPORT
  await clock.advance(pollMs)
  expect(fills).toEqual([''])
  expect(box.text).toBe('')
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(lines(logged)).toEqual(['jason bridge: armed by show_agents.', 'jason bridge: took a whisper out of the box (alone).'])
})

whispering('a whisper appended to a draft is taken off it, the draft put back as it was', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = 'Dear team, about'
  await clock.advance(pollMs)
  box.text = `Dear team, about\n${LIST}`
  await clock.advance(pollMs)
  expect(fills).toEqual(['Dear team, about'])
  expect(box.text).toBe('Dear team, about')
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_agents.',
    'jason bridge: took a whisper off the end of a draft and put the draft back (appended).',
  ])
})

whispering('a whisper that replaced a draft puts the draft back', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = REPORT
  await clock.advance(pollMs)
  expect(fills).toEqual(['half a thought'])
  expect(box.text).toBe('half a thought')
  expect(submitted).toEqual([])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_agents.',
    'jason bridge: took out a whisper that replaced a draft and put the draft back (replaced).',
  ])
})

whispering('where the box refuses to be emptied, the whisper stays and is still not sent', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on, { refuseFill: true })
  await card($, AGENTS_TOOL)
  box.text = LIST
  await clock.advance(10 * pollMs)
  expect(box.text).toBe(LIST)
  expect(submitted).toEqual([])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_agents.',
    'jason bridge: the box kept a whisper it was asked to give up (refused).',
  ])
})

whispering('while not armed a whisper is left in the box, and the next prompt is told nothing', async ($, on) => {
  const { clock, box, fills, submitted, reads, press } = setUp(on)
  box.text = LIST
  await clock.advance(10 * pollMs)
  expect(reads()).toBe(0)
  expect(fills).toEqual([])
  box.text = ''
  await sent($, 'what now?')
  expect(submitted).toEqual([{ text: 'what now?', asUser: false }])
})

whispering('the view a whisper named is handed to the next prompt the person sends, once, and to no bridged send', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = REPORT
  await clock.advance(pollMs)
  // The bridge's own send of a card's sentence carries no view.
  box.text = press(OPEN)
  await clock.advance(sendGapMs + pollMs)
  await sent($, 'what does it wait on?')
  await sent($, 'and then?')
  expect(submitted).toEqual([
    { text: OPEN, asUser: true },
    { text: 'what does it wait on?', asUser: false, context: [TOLD_REPORT] },
    { text: 'and then?', asUser: false },
  ])
  // The same view again is no change; another view is told once more.
  box.text = REPORT
  await clock.advance(pollMs)
  await sent($, 'one')
  box.text = LIST
  await clock.advance(pollMs)
  await sent($, 'two')
  expect(submitted.slice(3)).toEqual([
    { text: 'one', asUser: false },
    { text: 'two', asUser: false, context: [TOLD_LIST] },
  ])
  expect(lines(logged).filter(line => line.includes('context'))).toEqual([
    `jason bridge: added the card's view to the prompt's context: agent ${CMP}.`,
    "jason bridge: added the card's view to the prompt's context: list.",
  ])
})

for (const tool of [AGENTS_TOOL, AGENT_TOOL]) {
  whispering(`a fresh card from ${tool.slice(tool.lastIndexOf('__') + 2)} forgets the view`, async ($, on) => {
    const { clock, box, submitted, press } = setUp(on)
    await card($, AGENTS_TOOL)
    box.text = REPORT
    await clock.advance(pollMs)
    await card($, tool, 'toolu_2')
    await sent($, 'and now?')
    expect(submitted).toEqual([{ text: 'and now?', asUser: false }])
  })
}

whispering('another card\'s tool keeps the view; the session\'s end forgets it', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = LIST
  await clock.advance(pollMs)
  await card($, TODAY_TOOL, 'toolu_2')
  await $.session.end({ reason: 'clear' } as never)
  await sent($, 'hello')
  expect(submitted).toEqual([{ text: 'hello', asUser: false }])
})

whispering('after a Stop a whisper is still taken out of the box, and a draft put back, until ten minutes after the last card\'s call', async ($, on) => {
  const { clock, box, fills, submitted, reads, press } = setUp(on)
  await card($, AGENTS_TOOL)
  await stopPressed($)
  box.text = LIST
  await clock.advance(pollMs)
  expect(box.text).toBe('')
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = REPORT
  await clock.advance(pollMs)
  expect(box.text).toBe('half a thought')
  expect(fills).toEqual(['', 'half a thought'])
  expect(submitted).toEqual([])
  // Ten minutes after the card's call the bridge disarms: its timer is cancelled, and a whisper stays where it is.
  await clock.advance(armedForMs)
  const after = reads()
  box.text = LIST
  await clock.advance(10 * pollMs)
  expect(reads()).toBe(after)
  expect(box.text).toBe(LIST)
})

whispering('the view is told only within ten minutes of the last Agents card\'s call, another card\'s call keeping the bridge armed', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = REPORT
  await clock.advance(pollMs)
  await clock.advance(armedForMs / 2)
  await card($, TODAY_TOOL, 'toolu_2')
  await clock.advance(armedForMs / 2)
  await sent($, 'what now?')
  expect(submitted).toEqual([{ text: 'what now?', asUser: false }])
})

whispering('another card\'s tool keeps the view for the next prompt', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = LIST
  await clock.advance(pollMs)
  await card($, TODAY_TOOL, 'toolu_2')
  await sent($, 'hello')
  expect(submitted).toEqual([{ text: 'hello', asUser: false, context: [TOLD_LIST] }])
})

// The press stamp: the page puts each sentence into the box with its press's moment after it. The bridge sends only a
// sentence whose stamp it never saw, within a minute of the engine's clock, and sends it bare; the desktop app recalls an
// earlier message into the box with no event a plugin hears, so a recall must never match.

/** The stamp of a press at `at`, as the page writes it after the sentence. */
const stampOf = (at: number): string => ` ~${at.toString(36).padStart(8, '0')}`

test('a sentence the bridge sent, recalled into the box with no event, is never sent: it carries no stamp', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  // A further card's call, then the message sent before recalled into the box as the desktop app does it: no event.
  await card($, TODAY_TOOL, 'toolu_2')
  await clock.advance(sendGapMs)
  box.text = OPEN
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(box.text).toBe(OPEN)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: it carries no press stamp.')
})

test('the person\'s own Enter on a press left in the box enters without its stamp, which is spent: a recall of it is never sent', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on, { status: 'busy' })
  await card($)
  const filled = press(OPEN_QUESTION)
  box.text = filled
  await clock.advance(5 * pollMs)
  expect(submitted).toEqual([])
  // The person presses Enter on it themselves: the prompt enters bare.
  box.text = ''
  await $.prompt.submit({ text: filled, origin: { kind: 'composer' }, wait: false } as never)
  expect(submitted).toEqual([{ text: OPEN_QUESTION, asUser: false }])
  // A further card's call, the session idle, and the stamped text recalled into the box with no event: never sent.
  await card($, TODAY_TOOL, 'toolu_2')
  await clock.advance(sendGapMs)
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(box.text).toBe(filled)
  expect(lines(logged)).toEqual(expect.arrayContaining([
    'jason bridge: took the press stamp off open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV as it entered.',
    'jason bridge: did not send open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.',
  ]))
  // A prompt with words around a stamped sentence is the person's text, and enters as typed.
  await $.prompt.submit({ text: `${filled} and more`, origin: { kind: 'composer' }, wait: false } as never)
  expect(submitted[1]).toEqual({ text: `${filled} and more`, asUser: false })
})

test('a stamp more than a minute from the engine\'s clock when first read is not sent: a session on another computer', async ($, on) => {
  const { clock, box, submitted, logged } = setUp(on)
  await card($)
  for (const off of [-61_000, 61_000]) {
    box.text = `${OPEN}${stampOf(clock.now() + off)}`
    await clock.advance(5 * pollMs)
  }
  expect(submitted).toEqual([])
  expect(lines(logged).filter(line => line.includes('a minute'))).toEqual([
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp is more than a minute from this clock.',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp is more than a minute from this clock.',
  ])
})

test('a stamp an earlier session kept is never sent; the stamps seen here are kept in the plugin\'s own store, no text', async ($, on) => {
  const { clock, box, submitted, logged, press, store } = setUp(on, { stored: { 'bridge.stamps': [stampOf(1_000_000).slice(2)] } })
  await card($)
  box.text = press(OPEN)
  await clock.advance(5 * pollMs)
  expect(submitted).toEqual([])
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.')
  box.text = press(OPEN_QUESTION)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN_QUESTION])
  expect(store).toEqual({ 'bridge.stamps': [stampOf(1_000_000).slice(2), stampOf(1_001_500).slice(2)] })
})

test('the plugin\'s own store keeps the stamps of presses alone: a tilde and eight letters in the person\'s draft are never kept', async ($, on) => {
  const { clock, box, submitted, store, press } = setUp(on)
  await card($)
  box.text = 'cd ~username then'
  await clock.advance(pollMs)
  expect(store).toEqual({})
  const filled = press(OPEN)
  box.text = `cd ~username then${filled}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(store).toEqual({ 'bridge.stamps': [filled.slice(-8)] })
})

// The plugin's own store is best effort: where it fails or never answers, the bridge arms on the session's memory and
// the minute, and one line of the debug log says so, once.

const STORE_LINE = 'jason bridge: the plugin\'s own store did not answer; the press stamps seen are kept by this session alone.'

for (const how of ['throws', 'refuses', 'silent'] as const) {
  test(`where the plugin's own store ${how === 'silent' ? 'never answers' : how}, a card's call answers at once and arms as usual, and one line says so, once`, async ($, on) => {
    const { clock, box, submitted, logged, press, release } = setUp(on, { storeFails: how })
    const started = Date.now()
    await card($)
    expect(Date.now() - started).toBeLessThan(5_000)
    box.text = press(OPEN)
    await clock.advance(storeWaitMs + 10 * pollMs)
    await card($, TODAY_TOOL, 'toolu_2')
    box.text = press(OPEN_QUESTION)
    await clock.advance(storeWaitMs + 10 * pollMs)
    expect(submitted.map(each => each.text)).toEqual([OPEN, OPEN_QUESTION])
    expect(lines(logged).filter(line => line.includes('store'))).toEqual([STORE_LINE])
    release()
  })
}

test('a store whose writes fail is written again only for a stamp not seen before, and says so once', async ($, on) => {
  const { clock, box, submitted, logged, press, storeCalls } = setUp(on, { storeWritesFail: true })
  await card($)
  box.text = press(OPEN)
  await clock.advance(20 * pollMs)
  expect(storeCalls.sets).toBe(1)
  await card($, TODAY_TOOL, 'toolu_2')
  box.text = press(OPEN_QUESTION)
  await clock.advance(20 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN, OPEN_QUESTION])
  expect(storeCalls.sets).toBe(2)
  expect(lines(logged).filter(line => line.includes('store'))).toEqual([STORE_LINE])
})

test('a stamp another session kept after this one was armed is never sent: a read that first finds a stamp reads the store', async ($, on) => {
  const { clock, box, submitted, logged, press, write } = setUp(on)
  await card($)
  await clock.advance(pollMs)
  const filled = press(OPEN)
  write('bridge.stamps', [filled.slice(-8)])
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.')
})

test('a write another session made between this one\'s read and its write is kept: the write is made again on the new version', async ($, on) => {
  let other = true
  const { clock, box, submitted, press, store, write } = setUp(on, {
    duringStoreRead: () => {
      if (!other) return
      other = false
      write('bridge.stamps', ['0000abcd'])
    },
  })
  await card($)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(2 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(store).toEqual({ 'bridge.stamps': ['0000abcd', filled.slice(-8)] })
})

test('the moment a card\'s call began is read beside the call, never before it: a clock slow to answer never holds the card back', async ($, on) => {
  let holding = false
  let release = (): void => {}
  const gate = new Promise<void>(resolve => { release = resolve })
  let started = false
  const { logged } = setUp(on, {
    beforeNow: async () => {
      if (holding) await gate
    },
    duringCard: async () => {
      started = true
    },
  })
  holding = true
  const call = card($)
  await new Promise(resolve => setTimeout(resolve, 100))
  expect(started).toBe(true)
  holding = false
  release()
  await call
  expect(lines(logged)).toContain('jason bridge: armed by show_today.')
  // The session's end cancels the bridge's timer, which this clock would run in real time.
  await $.session.end({ reason: 'clear' } as never)
})

test('a read that took its moment before a card\'s call armed the bridge, and came back after it, acts on nothing', async ($, on) => {
  let holding = false
  let release = (): void => {}
  const gate = new Promise<void>(resolve => { release = resolve })
  const { clock, box, submitted, logged, press } = setUp(on, {
    duringRead: async () => {
      if (!holding) return
      holding = false
      await gate
    },
  })
  await card($)
  holding = true
  // A read begins, and is slow to come back; meanwhile the clock moves on and a card's call arms the bridge anew.
  await clock.advance(pollMs)
  await clock.advance(100)
  await card($, TODAY_TOOL, 'toolu_2')
  release()
  await clock.settle()
  expect(lines(logged)).toEqual(['jason bridge: armed by show_today.', 'jason bridge: armed by show_today.'])
  // Still armed: the card's press is sent.
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
})

whispering('a whisper that lands while a sentence waits for idle puts the sentence back, unsent, and the log says so', async ($, on) => {
  const { clock, box, fills, submitted, session, logged, press } = setUp(on, { status: 'busy' })
  await card($, AGENTS_TOOL)
  const filled = press(OPEN)
  box.text = filled
  await clock.advance(5 * pollMs)
  box.text = LIST
  await clock.advance(pollMs)
  expect(fills).toEqual([filled])
  expect(box.text).toBe(filled)
  session.status = 'idle'
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_agents.',
    'jason bridge: left open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV in the box until the session is idle.',
    'jason bridge: took out a whisper that replaced a draft and put the draft back (replaced).',
    'jason bridge: a whisper came while open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV waited; it is back in the box, unsent, for the person\'s Enter.',
  ])
})

whispering('the view is told only within ten minutes of the moment the card\'s call began, as the page counts them, not its end', async ($, on) => {
  let slow = true
  const { clock, box, submitted } = setUp(on, {
    duringCard: async () => {
      if (!slow) return
      slow = false
      await clock.advance(5_000)
    },
  })
  await card($, AGENTS_TOOL)
  box.text = LIST
  await clock.advance(pollMs)
  // Past ten minutes from the call's start, within ten from its end: the page whispers no more, and no view is told.
  await clock.set(1_000_000 + armedForMs + 1)
  await sent($, 'what now?')
  expect(submitted).toEqual([{ text: 'what now?', asUser: false }])
})

whispering('the view is told only within ten minutes of the moment the card\'s facts were read, its own as_of, as the page counts them', async ($, on) => {
  // The card's facts were read two minutes before the call came back to the bridge: a call held at a permission prompt.
  const read = 1_000_000 - 120_000
  const { clock, box, submitted } = setUp(on, { cardResult: { structuredContent: { card: 'agents', as_of: new Date(read).toISOString() } } })
  await card($, AGENTS_TOOL)
  box.text = LIST
  await clock.advance(pollMs)
  await clock.set(read + armedForMs - 1_000)
  await sent($, 'and now?')
  await clock.set(read + armedForMs + 1)
  box.text = REPORT
  await clock.advance(pollMs)
  await sent($, 'what now?')
  expect(submitted).toEqual([{ text: 'and now?', asUser: false, context: [TOLD_LIST] }, { text: 'what now?', asUser: false }])
})

test('a prompt the host itself adds (isMeta) is never read as a press: it enters as it is, and its stamp is spent all the same', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($)
  const filled = press(OPEN)
  await $.prompt.submit({ text: filled, origin: { kind: 'composer' }, isMeta: true, wait: false } as never)
  expect(submitted).toEqual([{ text: filled, asUser: false }])
  expect(lines(logged)).toEqual(['jason bridge: armed by show_today.'])
  expect(box.text).toBe('')
  // The same press in the box afterwards carries a stamp seen before: never sent.
  box.text = filled
  await clock.advance(5 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.')
})

test('a command\'s line is never read as a press: it enters as typed, and the stamp in it is spent', async ($, on) => {
  const { clock, box, submitted, press } = setUp(on)
  await card($)
  const filled = press(OPEN)
  await $.prompt.submit({ text: filled, command: { name: 'note', args: filled }, origin: { kind: 'composer' }, wait: false } as never)
  expect(submitted).toEqual([{ text: filled, asUser: false }])
  box.text = filled
  await clock.advance(5 * pollMs)
  expect(submitted).toHaveLength(1)
})

// A press with a draft in the box: the desktop app puts the page's fill into the box at the caret, with nothing between,
// at the end of the person's draft or inside it. The bridge sends the press as it sends one alone in the box, without
// its stamp, and puts the draft back as it was.

const DRAFT = 'мой черновик'
const OPEN_OTHER = 'Show the approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAW in the Needs you card.'

test('a press at the end of the person\'s draft, nothing between them, is sent without its stamp, and the draft put back', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = DRAFT
  await clock.advance(pollMs)
  // The box as the desktop app left it after a press on a card, letter for letter.
  box.text = `${DRAFT}${press(OPEN_OTHER)}`
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN_OTHER, asUser: true }])
  expect(fills).toEqual(['', DRAFT])
  expect(box.text).toBe(DRAFT)
  // The draft put back is the person's again: never sent, never taken again.
  await clock.advance(sendGapMs + 10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(fills).toHaveLength(2)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_agents.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAW.',
    'jason bridge: put back the draft a card sentence was put into.',
  ])
})

test('a press inside the person\'s draft, the draft around it as it stood, is sent, and the draft put back', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on)
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  expect(fills).toEqual(['', 'Dear team, see below'])
  expect(box.text).toBe('Dear team, see below')
})

test('while the agent works a press in the person\'s draft waits in the box as it stands, and once idle it is sent and the draft put back', async ($, on) => {
  const { clock, box, fills, submitted, session, logged, press } = setUp(on, { status: 'busy' })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  const filled = `half a thought${press(OPEN)}`
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(filled)
  session.status = 'idle'
  await clock.advance(pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  expect(fills).toEqual(['', 'half a thought'])
  expect(box.text).toBe('half a thought')
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: left open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV in the box until the session is idle.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: put back the draft a card sentence was put into.',
  ])
})

test('a key the person types while a press in their draft waits abandons it: nothing is sent, the box is as they left it', async ($, on) => {
  const { clock, box, fills, submitted, session, logged, press } = setUp(on, { status: 'busy' })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  const filled = `half a thought${press(OPEN)}`
  box.text = filled
  await clock.advance(5 * pollMs)
  // The person types on; the engine reports the key.
  box.text = `${filled}!`
  await typed($, filled, '!')
  session.status = 'idle'
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(`${filled}!`)
  // Taken back to the draft, and the same press put in it again with no event: its stamp was seen.
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = filled
  await clock.advance(5 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(filled)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.')
})

test('the person\'s draft deleted around a waiting press, with no event, makes the press theirs: never sent, left in the box', async ($, on) => {
  const { clock, box, fills, submitted, session, logged, press } = setUp(on, { status: 'busy' })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  const alone = press(OPEN)
  box.text = `half a thought${alone}`
  await clock.advance(5 * pollMs)
  // The desktop app reports no event for the person's keys.
  box.text = alone
  await clock.advance(pollMs)
  session.status = 'idle'
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual([])
  expect(box.text).toBe(alone)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: the box changed around it before it was sent.')
})

test('a press in the person\'s draft the bridge will not send stays in the box as it stands, and the log says why', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($)
  /** The draft read alone, then `text` put at its end; read until the bridge has acted. */
  const pressIntoDraft = async (text: string): Promise<string> => {
    box.text = 'my draft'
    await clock.advance(pollMs)
    box.text = `my draft${text}`
    await clock.advance(5 * pollMs)
    return box.text
  }
  // A stamp more than a minute from the engine's clock.
  await pressIntoDraft(`${OPEN}${stampOf(clock.now() - 61_000)}`)
  // One is sent for the card's call; the next waits for a further call.
  await pressIntoDraft(press(OPEN_QUESTION))
  expect(box.text).toBe('my draft')
  await clock.advance(sendGapMs)
  const spent = await pressIntoDraft(press(OPEN))
  expect(box.text).toBe(spent)
  // A stamp seen before: that press's own, put into the draft again.
  await pressIntoDraft(spent.slice('my draft'.length))
  // After a Stop.
  await stopPressed($)
  const stopped = await pressIntoDraft(press(OPEN_LAST))
  expect(box.text).toBe(stopped)
  expect(submitted).toEqual([{ text: OPEN_QUESTION, asUser: true }])
  expect(fills).toEqual(['', 'my draft'])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp is more than a minute from this clock.',
    'jason bridge: sent open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: put back the draft a card sentence was put into.',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its card\'s call already had its sentence.',
    'jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.',
    // The send of more drew no row here: its view's wait ends five seconds after it, beside the reads.
    UNDRAWN,
    'jason bridge: sends ended (stop); whispers are still taken out until the ten minutes are over.',
    'jason bridge: did not send open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAW: a Stop came after its card\'s call.',
  ])
})

test('a stamp another session kept after this one was armed is never sent from a draft either: the read reads the store first', async ($, on) => {
  const { clock, box, submitted, logged, press, write } = setUp(on)
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  const filled = press(OPEN)
  write('bridge.stamps', [filled.slice(-8)])
  box.text = `half a thought${filled}`
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(box.text).toBe(`half a thought${filled}`)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV: its press stamp was seen before.')
})

test('a press in the person\'s draft whose send does not enter puts the draft back, the sentence where it stood, unstamped', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on, { drop: 'a Stop stands' })
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  const back = `Dear team, ${OPEN}see below`
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  expect(fills).toEqual(['', back])
  expect(box.text).toBe(back)
  // Accounted for before its fill: never sent from there.
  await clock.advance(sendGapMs + 10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(box.text).toBe(back)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: the send of open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV did not enter.',
    'jason bridge: put open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV back into the empty box, in the draft it was put into.',
  ])
})

test('an emptying fill no app answered, with a press in the person\'s draft: the box it emptied gets the draft back, the sentence in it, unsent', async ($, on) => {
  const { clock, box, fills, submitted, press } = setUp(on, { unanswered: 'landed' })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(20 * pollMs)
  expect(submitted).toEqual([])
  expect(fills).toEqual(['', `half a thought${OPEN}`])
  expect(box.text).toBe(`half a thought${OPEN}`)
})

whispering('a whisper put inside the person\'s draft is taken out, the draft put back as it was, and its view told next', async ($, on) => {
  const { clock, box, fills, submitted, logged } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${LIST}see below`
  await clock.advance(pollMs)
  expect(fills).toEqual(['Dear team, see below'])
  expect(box.text).toBe('Dear team, see below')
  await clock.advance(10 * pollMs)
  expect(submitted).toEqual([])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_agents.',
    'jason bridge: took a whisper out from inside a draft and put the draft back (inserted).',
  ])
  await sent($, 'and now?')
  expect(submitted).toEqual([{ text: 'and now?', asUser: false, context: [TOLD_LIST] }])
})

test('the person\'s own Enter on a draft with a press in it enters as typed and spends the stamp: a recall of it is never sent', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($, AGENTS_TOOL)
  box.text = DRAFT
  await clock.advance(pollMs)
  // The press put into the draft, and the person's own Enter on it before any read found it.
  const filled = `${DRAFT}${press(OPEN_OTHER)}`
  await $.prompt.submit({ text: filled, origin: { kind: 'composer' }, wait: false } as never)
  expect(submitted).toEqual([{ text: filled, asUser: false }])
  // The box empties, the same draft is typed again, and the message is recalled into the box within the minute, no event.
  box.text = ''
  await clock.advance(pollMs)
  box.text = DRAFT
  await clock.advance(pollMs)
  box.text = filled
  await clock.advance(10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(box.text).toBe(filled)
  expect(lines(logged)).toContain('jason bridge: did not send open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAW: its press stamp was seen before.')
})

// What the bridge emptied the box of, once the send came back: the draft a press replaced or was put into, or what a
// send that did not go gives back. It goes back only into an empty box, at once or at a later read while the box
// stands empty, and never late: the box holding anything else, a prompt of the person's that enters and the disarm
// drop it.

/** A submit the engine holds until the test lets it go. */
const holding = (): { hold: Promise<void>; release: () => void } => {
  let release = (): void => {}
  const hold = new Promise<void>(resolve => { release = resolve })
  return { hold, release }
}

test('a draft the box refuses to take back stays owed: a later read puts it back once the box takes it, and says so once', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, fills, submitted, logged, faults, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(box.text).toBe('')
  // A dialog holds the keys as the send enters: the box refuses the draft, read after read, and nothing is said yet.
  faults.refuseText = true
  release()
  await clock.advance(5 * pollMs)
  expect(box.text).toBe('')
  expect(fills.filter(text => text === 'half a thought').length).toBeGreaterThan(1)
  expect(lines(logged).slice(1)).toEqual(['jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.'])
  // The dialog closes: the next read puts the draft back, and says so once.
  faults.refuseText = false
  await clock.advance(pollMs)
  expect(box.text).toBe('half a thought')
  expect(lines(logged).slice(1)).toEqual(['jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.', 'jason bridge: put back the draft a card sentence was put into.'])
  // Back in the box, it is owed no more: emptied by the person with no event, the box is never filled again.
  const after = fills.length
  box.text = ''
  await clock.advance(10 * pollMs)
  expect(fills).toHaveLength(after)
  expect(box.text).toBe('')
})

test('a read that rejects while the box stands empty keeps the draft owed: the next read that answers puts it back', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, submitted, logged, faults, press } = setUp(on, { hold })
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  faults.rejectReads = true
  release()
  await clock.advance(5 * pollMs)
  expect(box.text).toBe('')
  faults.rejectReads = false
  await clock.advance(pollMs)
  expect(box.text).toBe('Dear team, see below')
  expect(lines(logged).slice(1)).toEqual(['jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.', 'jason bridge: put back the draft a card sentence was put into.'])
})

test('a read that rejects, with nothing owed, acts on nothing and fails nothing: the next read that answers sends', async ($, on) => {
  const { clock, box, submitted, logged, faults, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  faults.rejectReads = true
  await clock.advance(5 * pollMs)
  expect(submitted).toEqual([])
  faults.rejectReads = false
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(lines(logged).slice(1)).toEqual(['jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.'])
})

test('reads that reject past the ten minutes still end them: the bridge is disarmed, and its timer reads no more', async ($, on) => {
  const { clock, logged, faults, reads } = setUp(on)
  await card($)
  await clock.advance(armedForMs - 2 * pollMs)
  faults.rejectReads = true
  await clock.advance(4 * pollMs)
  const after = reads()
  await clock.advance(10 * pollMs)
  expect(reads()).toBe(after)
  expect(lines(logged)).toEqual(['jason bridge: armed by show_today.', 'jason bridge: disarmed (ten minutes).'])
})

test('a key typed while the box stands empty costs the draft a press was put into: dropped, said once, never filled over the key or after it', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, fills, submitted, logged, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  box.text = 'n'
  await typed($, '', 'n')
  release()
  await clock.advance(5 * pollMs)
  expect(box.text).toBe('n')
  // The key deleted again: the box stands empty, and the draft does not come back after it.
  box.text = ''
  await edited($, 'n', 0, 1, '')
  await clock.advance(10 * pollMs)
  expect(box.text).toBe('')
  expect(fills).toEqual([''])
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put back the draft a card sentence was put into: the box was not empty.',
  ])
})

test('a second press while the box stands empty costs the draft too: dropped, said once, and the press left for the person', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, fills, submitted, logged, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  const second = press(OPEN_QUESTION)
  box.text = second
  await clock.advance(2 * pollMs)
  release()
  await clock.advance(10 * pollMs)
  expect(box.text).toBe(second)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(fills).toEqual([''])
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: did not send open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV: its card\'s call already had its sentence.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put back the draft a card sentence was put into: the box was not empty.',
  ])
})

whispering('a whisper said into the box while it stands empty costs the draft, and is taken out, never filled back', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, fills, submitted, logged, faults, press } = setUp(on, { hold })
  await card($, AGENTS_TOOL)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN_OTHER)}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN_OTHER])
  faults.refuseText = true
  release()
  await clock.advance(3 * pollMs)
  // The card's page says the view into the box while the draft is still owed; then the box takes fills again.
  box.text = REPORT
  faults.refuseText = false
  await clock.advance(10 * pollMs)
  expect(box.text).toBe('')
  expect(fills.filter(text => text === REPORT)).toEqual([])
  expect(submitted).toHaveLength(1)
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAW.',
    'jason bridge: did not put back the draft a card sentence was put into: the box was not empty.',
    'jason bridge: took a whisper out of the box (alone).',
  ])
})

test('a prompt of the person\'s that enters while the draft is owed drops it: the draft never comes back after it', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, submitted, logged, faults, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  faults.refuseText = true
  release()
  await clock.advance(3 * pollMs)
  // A message the person sends from their phone while the box stands empty; then the dialog closes.
  await $.prompt.submit({ text: 'from my phone', origin: { kind: 'bridge' }, wait: false } as never)
  faults.refuseText = false
  await clock.advance(10 * pollMs)
  expect(box.text).toBe('')
  expect(submitted.map(each => each.text)).toEqual([OPEN, 'from my phone'])
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put back the draft a card sentence was put into: a prompt of the person\'s entered first.',
  ])
})

test('a read while the person\'s own prompt is entering never puts the draft back after it: the prompt that entered drops it', async ($, on) => {
  const { hold, release } = holding()
  let entering = async (): Promise<void> => {}
  const { clock, box, fills, submitted, logged, faults, press } = setUp(on, {
    hold,
    duringSubmit: async text => {
      if (text === 'from my phone') await entering()
    },
  })
  let from = 0
  entering = async () => {
    // The box takes fills again, and a read comes while the person's prompt is on its way in.
    from = fills.length
    faults.refuseText = false
    await clock.advance(pollMs)
  }
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  faults.refuseText = true
  release()
  await clock.advance(3 * pollMs)
  await $.prompt.submit({ text: 'from my phone', origin: { kind: 'bridge' }, wait: false } as never)
  await clock.advance(10 * pollMs)
  expect(box.text).toBe('')
  expect(fills.slice(from)).toEqual([])
  expect(submitted.map(each => each.text)).toEqual([OPEN, 'from my phone'])
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put back the draft a card sentence was put into: a prompt of the person\'s entered first.',
  ])
})

test('a send that comes back while an earlier draft is still owed drops that draft, said once, and the later one is owed', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, submitted, logged, faults, press } = setUp(on, { hold })
  await card($)
  box.text = 'first draft'
  await clock.advance(pollMs)
  box.text = `first draft${press(OPEN)}`
  await clock.advance(2 * pollMs)
  // While that send is on its way, the agent draws a card again, and the person presses on it with a second draft.
  await clock.advance(sendGapMs)
  await card($, TODAY_TOOL, 'toolu_2')
  box.text = 'second draft'
  await clock.advance(pollMs)
  box.text = `second draft${press(OPEN_QUESTION)}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN, OPEN_QUESTION])
  // Both sends enter while a dialog holds the keys; then it closes.
  faults.refuseText = true
  release()
  await clock.advance(3 * pollMs)
  faults.refuseText = false
  await clock.advance(10 * pollMs)
  expect(box.text).toBe('second draft')
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: sent open-question dec_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: did not put back the draft a card sentence was put into: the box was owed another after it.',
    // The later send took the one wait for a row over: the earlier one's view ends with none.
    UNDRAWN,
    'jason bridge: put back the draft a card sentence was put into.',
  ])
})

for (const how of ['ten minutes', 'end'] as const)
  test(`the draft owed is dropped when the bridge is disarmed (${how}), and said once`, async ($, on) => {
    const { hold, release } = holding()
    const { clock, box, logged, faults, press } = setUp(on, { hold })
    await card($)
    box.text = 'half a thought'
    await clock.advance(pollMs)
    box.text = `half a thought${press(OPEN)}`
    await clock.advance(2 * pollMs)
    faults.refuseText = true
    release()
    await clock.advance(3 * pollMs)
    if (how === 'end') await $.session.end({ reason: 'clear' } as never)
    else await clock.set(1_000_000 + armedForMs)
    await clock.advance(pollMs)
    faults.refuseText = false
    await clock.advance(10 * pollMs)
    expect(box.text).toBe('')
    expect(lines(logged).slice(1)).toEqual([
      'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
      // The clock set ten minutes on runs the view's wait for a row out first; the session's end leaves it running.
      ...(how === 'ten minutes' ? [UNDRAWN] : []),
      `jason bridge: disarmed (${how}).`,
      'jason bridge: did not put back the draft a card sentence was put into: the bridge was disarmed.',
    ])
  })

for (const how of ['ten minutes', 'end'] as const)
  test(`a send that comes back once the bridge was disarmed (${how}) never fills the box: the draft is dropped at once, and said once`, async ($, on) => {
    const { hold, release } = holding()
    const { clock, box, fills, submitted, logged, press } = setUp(on, { hold })
    await card($)
    // The press comes in the last seconds of the ten minutes.
    await clock.set(1_000_000 + armedForMs - 2_000)
    box.text = 'half a thought'
    await clock.advance(pollMs)
    box.text = `half a thought${press(OPEN)}`
    await clock.advance(2 * pollMs)
    expect(submitted.map(each => each.text)).toEqual([OPEN])
    // The bridge is disarmed while the send is still on its way; then the send enters.
    if (how === 'end') await $.session.end({ reason: 'clear' } as never)
    else await clock.advance(2_000)
    await clock.advance(pollMs)
    release()
    await clock.advance(10 * pollMs)
    expect(box.text).toBe('')
    expect(fills).toEqual([''])
    expect(lines(logged).slice(1)).toEqual([
      `jason bridge: disarmed (${how}).`,
      'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
      'jason bridge: did not put back the draft a card sentence was put into: the bridge was disarmed.',
    ])
  })

test('a Stop while the draft is owed keeps it owed: the draft comes back once the box takes it', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, logged, faults, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  faults.refuseText = true
  release()
  await clock.advance(3 * pollMs)
  await stopPressed($)
  faults.refuseText = false
  await clock.advance(pollMs)
  expect(box.text).toBe('half a thought')
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: sends ended (stop); whispers are still taken out until the ten minutes are over.',
    'jason bridge: put back the draft a card sentence was put into.',
  ])
})

test('a draft the box holds otherwise than it was given is said so in one line, and is owed no more', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on, { landsAs: text => text.replace(/​/g, '') })
  await card($)
  const draft = 'half​ a thought'
  box.text = draft
  await clock.advance(pollMs)
  box.text = `${draft}${press(OPEN)}`
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  expect(box.text).toBe('half a thought')
  await clock.advance(10 * pollMs)
  expect(fills).toEqual(['', draft])
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: put back the draft a card sentence was put into.',
    'jason bridge: the box holds what was put back otherwise than it was given.',
  ])
})

test('what a send that did not enter gives back is owed the same way: the draft with the sentence in it, once the box takes it', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, submitted, logged, faults, press } = setUp(on, { hold, drop: 'a Stop stands' })
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  faults.refuseText = true
  release()
  await clock.advance(3 * pollMs)
  expect(box.text).toBe('')
  expect(lines(logged).slice(1)).toEqual(['jason bridge: the send of open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV did not enter.'])
  faults.refuseText = false
  await clock.advance(pollMs)
  expect(box.text).toBe(`Dear team, ${OPEN}see below`)
  expect(lines(logged).slice(1)).toEqual([
    'jason bridge: the send of open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV did not enter.',
    'jason bridge: put open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV back into the empty box, in the draft it was put into.',
  ])
  expect(submitted).toHaveLength(1)
})

test('a put-back no app answered that landed all the same is found by the next read: owed no more, and said put back', async ($, on) => {
  const { hold, release } = holding()
  const { clock, box, fills, logged, faults, press } = setUp(on, { hold })
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = `half a thought${press(OPEN)}`
  await clock.advance(2 * pollMs)
  faults.landsUnanswered = true
  release()
  await clock.advance(10 * pollMs)
  expect(box.text).toBe('half a thought')
  expect(fills).toEqual(['', 'half a thought'])
  expect(lines(logged).slice(1)).toEqual(['jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.', 'jason bridge: put back the draft a card sentence was put into.'])
})

// The caret goes back where the press stood: the page's press stood at the caret, and the box put back is the person's.

test('the draft put back after a press inside it has the caret at the press\'s place', async ($, on) => {
  const { clock, box, fills, carets, press } = setUp(on)
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  expect(fills).toEqual(['', 'Dear team, see below'])
  expect(carets).toEqual([undefined, 'Dear team, '.length])
})

test('what a send that did not enter gives back has the caret after the sentence, where the press left it', async ($, on) => {
  const { clock, box, fills, carets, press } = setUp(on, { drop: 'a Stop stands' })
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  expect(fills).toEqual(['', `Dear team, ${OPEN}see below`])
  expect(carets).toEqual([undefined, `Dear team, ${OPEN}`.length])
  expect(box.text).toBe(`Dear team, ${OPEN}see below`)
})

test('a draft a press took the place of is put back with the box\'s own caret, at its end', async ($, on) => {
  const { clock, box, fills, carets, press } = setUp(on)
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(fills).toEqual(['', 'half a thought'])
  expect(carets).toEqual([undefined, undefined])
})

// The view follows a message the bridge sent, as it does after the agents strip's press, beside the bridge and never in
// its way: once a send entered, a bounded wait for its row, then one move asked to the row's top, and one debug line;
// the reads, the sends and the draft owed go on at once, as before. The engine draws a row some time after the send;
// here a test draws it, the stand-in engine drawing none. The kit answers no move of a transcript row: a move asked ends
// in its error, caught, and is logged as a move that failed, so here that line says a move was asked; how each answer of
// the engine is logged is held in the core's own tests.

const PLUGIN_ORIGIN = { kind: 'plugin', name: 'jason', asUser: true } as const
const ASKED = 'jason bridge: moving the view to the message the bridge sent failed; it stays where it is.'
const UNDRAWN = 'jason bridge: the message the bridge sent was not drawn within five seconds; the view stays where it is.'

/** A user-role transcript row as the engine draws one: the message's id, what it shows and where it came from. */
const message = (requestId: string, text: string, origin: unknown = PLUGIN_ORIGIN) => ({
  plugin: 'jason',
  component: 'UserMessage',
  requestId,
  surface: 'desktop',
  props: { text, origin, isExpanded: true },
} as const)

/** The test kit's own `$`, as far as drawing a row goes. */
type Draws = { ui: { mount: (input: never) => Promise<{ unmount: () => Promise<void> }> } }

/** The engine draws the row of a message in the transcript. */
const draw = async ($: Draws, row: ReturnType<typeof message>): Promise<void> => {
  const drawn = await $.ui.mount(row as never)
  await drawn.unmount()
}

/** The lines of the view's following alone: every one of them names the message the bridge sent, or the view's move. */
const viewLines = (logged: readonly { text: string; to: string }[]): string[] =>
  lines(logged).filter(line => line.includes('the message the bridge sent') || line.includes('no way to move the view'))

test('once a send entered and its row is drawn, one move to that row is asked and logged, and nothing more is sent', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  await draw($, message('msg_1', OPEN))
  await clock.settle()
  expect(lines(logged)).toEqual(['jason bridge: armed by show_today.', 'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.', ASKED])
  await clock.advance(rowWaitMs + 10 * pollMs)
  expect(submitted).toHaveLength(1)
  expect(lines(logged)).toHaveLength(3)
})

test('a press that replaced the person\'s draft: the draft is back at once, before the row is drawn, and the move is asked after', async ($, on) => {
  const { clock, box, fills, submitted, logged, press } = setUp(on)
  await card($)
  box.text = 'half a thought'
  await clock.advance(pollMs)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toEqual([{ text: OPEN, asUser: true }])
  // No row is drawn yet and the follow still waits for it: the draft is already back.
  expect(box.text).toBe('half a thought')
  expect(fills).toEqual(['', 'half a thought'])
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
    'jason bridge: put back the draft a card sentence replaced.',
  ])
  await draw($, message('msg_1', OPEN))
  await clock.settle()
  expect(lines(logged).slice(3)).toEqual([ASKED])
  expect(submitted).toHaveLength(1)
  expect(fills).toHaveLength(2)
  expect(box.text).toBe('half a thought')
})

test('a press put into the person\'s draft: the draft is back at once with the caret at the press\'s place, and the move is asked after', async ($, on) => {
  const { clock, box, fills, carets, logged, press } = setUp(on)
  await card($)
  box.text = 'Dear team, see below'
  await clock.advance(pollMs)
  box.text = `Dear team, ${press(OPEN)}see below`
  await clock.advance(2 * pollMs)
  expect(box.text).toBe('Dear team, see below')
  expect(fills).toEqual(['', 'Dear team, see below'])
  expect(carets).toEqual([undefined, 'Dear team, '.length])
  expect(viewLines(logged)).toEqual([])
  await draw($, message('msg_1', OPEN))
  await clock.settle()
  expect(viewLines(logged)).toEqual([ASKED])
})

test('the follow never holds a read: while it waits the box is read on, and a later card\'s press is sent and takes the wait over', async ($, on) => {
  const { clock, box, submitted, logged, press, reads } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toHaveLength(1)
  const before = reads()
  await clock.advance(3 * pollMs)
  expect(reads()).toBe(before + 3)
  await card($, TODAY_TOOL, 'toolu_2')
  box.text = press(OPEN_QUESTION)
  await clock.advance(2 * pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN, OPEN_QUESTION])
  // The first send's wait was taken over by the second's: it ended with no row, and the second's row is followed.
  await draw($, message('msg_2', OPEN_QUESTION))
  await clock.settle()
  expect(viewLines(logged)).toEqual([UNDRAWN, ASKED])
})

test('with no row drawn within five seconds nothing is moved and one line says so, once; a row drawn later asks nothing', async ($, on) => {
  const { clock, box, submitted, logged, press } = setUp(on)
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  expect(submitted).toHaveLength(1)
  await clock.advance(rowWaitMs - pollMs)
  expect(viewLines(logged)).toEqual([])
  await clock.advance(pollMs)
  expect(viewLines(logged)).toEqual([UNDRAWN])
  await draw($, message('msg_1', OPEN))
  await clock.advance(rowWaitMs)
  expect(viewLines(logged)).toEqual([UNDRAWN])
  expect(submitted).toHaveLength(1)
})

test('only the row of the message just sent is followed: never one of the same words drawn before, the person\'s, or another plugin\'s', async ($, on) => {
  const { clock, box, logged, press } = setUp(on)
  await card($)
  await draw($, message('msg_before', OPEN))
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  await draw($, message('msg_before', OPEN))
  await draw($, message('msg_typed', OPEN, { kind: 'composer' }))
  await draw($, message('msg_other', OPEN, { kind: 'plugin', name: 'notes', asUser: true }))
  await draw($, message('msg_more', OPEN_QUESTION))
  await clock.advance(rowWaitMs)
  expect(viewLines(logged)).toEqual([UNDRAWN])
})

test('a send that did not enter asks for no move and waits on no row', async ($, on) => {
  const { clock, box, logged, press } = setUp(on, { drop: 'a Stop stands' })
  await card($)
  box.text = press(OPEN)
  await clock.advance(2 * pollMs)
  await draw($, message('msg_1', OPEN))
  await clock.advance(rowWaitMs + pollMs)
  expect(lines(logged)).toEqual([
    'jason bridge: armed by show_today.',
    'jason bridge: the send of open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV did not enter.',
    'jason bridge: put open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV back into the empty box.',
  ])
})

test('a send that waited for idle is followed the same way once it is sent', async ($, on) => {
  const { clock, box, submitted, logged, press, session } = setUp(on, { status: 'busy' })
  await card($)
  box.text = press(OPEN)
  await clock.advance(4 * pollMs)
  expect(submitted).toEqual([])
  session.status = 'idle'
  await clock.advance(pollMs)
  expect(submitted.map(each => each.text)).toEqual([OPEN])
  await draw($, message('msg_1', OPEN))
  await clock.settle()
  expect(viewLines(logged)).toEqual([ASKED])
})

// What ends sends ends no follow. A Stop, the session's end and the disarm at ten minutes each leave a send's follow to
// run on to its bound: a row of the sent message drawn within its five seconds is still moved to. The follow sends
// nothing, types nothing into the box and holds nothing: the draft the press replaced is already the person's again,
// and the reads go on or stop as the Stop, the end or the disarm left them.
for (const how of ['a Stop', 'the session\'s end', 'the disarm at ten minutes'] as const)
  test(`after ${how} a send's follow runs on to its bound, the row drawn then still moved to, and nothing is sent, typed or held`, async ($, on) => {
    const { clock, box, fills, submitted, logged, press, reads } = setUp(on)
    await card($)
    // The disarm comes at the first read past ten minutes from the card's call, so that press comes in their last seconds.
    if (how === 'the disarm at ten minutes') await clock.set(1_000_000 + armedForMs - 2_000)
    box.text = 'half a thought'
    await clock.advance(pollMs)
    box.text = press(OPEN)
    await clock.advance(2 * pollMs)
    const sentAt = clock.now()
    expect(submitted.map(each => each.text)).toEqual([OPEN])
    expect(box.text).toBe('half a thought')
    expect(fills).toEqual(['', 'half a thought'])
    if (how === 'a Stop') await stopPressed($)
    else if (how === 'the session\'s end') await $.session.end({ reason: 'clear' } as never)
    else await clock.advance(2_000)
    const readsAfter = reads()
    expect(viewLines(logged)).toEqual([])
    // The last moment of the follow's five seconds: the row is drawn only now, and the move is still asked.
    await clock.set(sentAt + rowWaitMs - pollMs)
    await draw($, message('msg_1', OPEN))
    await clock.settle()
    await clock.advance(rowWaitMs)
    expect(lines(logged)).toEqual([
      'jason bridge: armed by show_today.',
      'jason bridge: sent open-approval apr_01ARZ3NDEKTSV4RRFFQ69G5FAV.',
      'jason bridge: put back the draft a card sentence replaced.',
      how === 'a Stop'
        ? 'jason bridge: sends ended (stop); whispers are still taken out until the ten minutes are over.'
        : `jason bridge: disarmed (${how === 'the session\'s end' ? 'end' : 'ten minutes'}).`,
      ASKED,
    ])
    expect(submitted).toHaveLength(1)
    expect(fills).toEqual(['', 'half a thought'])
    expect(box.text).toBe('half a thought')
    // A Stop leaves the timer reading the box for the rest of the ten minutes; the end and the disarm cancel it.
    if (how === 'a Stop') expect(reads()).toBeGreaterThan(readsAfter)
    else expect(reads()).toBe(readsAfter)
  })
