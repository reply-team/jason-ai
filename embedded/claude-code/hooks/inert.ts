// Whether this session is itself Jason's work: a launched run, a confined run or a Desktop chat turn.
// There the plugin offers no tool and draws nothing. Plain code: it imports nothing from the engine.

export type InertValues = {
  JASON_ATTEMPT_ID?: string | undefined
  JASON_CONFINED?: string | undefined
  JASON_CHAT_TURN?: string | undefined
}

export const isInert = (values: InertValues): boolean =>
  [values.JASON_ATTEMPT_ID, values.JASON_CONFINED, values.JASON_CHAT_TURN].some(v => typeof v === 'string' && v !== '')

// The engine wants each variable name as a literal, so they are read one by one, here, for every card.
export async function isInertSession($: { env: { get: (name: string) => Promise<string | undefined> } }): Promise<boolean> {
  return isInert({
    JASON_ATTEMPT_ID: await $.env.get('JASON_ATTEMPT_ID'),
    JASON_CONFINED: await $.env.get('JASON_CONFINED'),
    JASON_CHAT_TURN: await $.env.get('JASON_CHAT_TURN'),
  })
}
