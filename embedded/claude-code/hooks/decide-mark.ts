// The mark: a short digest of exactly what the Needs you card shows of an item, so a press decides only the text the
// person read. The server computes it over the same `approval get` / `decision get` answer and hands it to the
// model; the model passes it to `decide`; every press reads the item again and compares. This file is the plugin's
// copy of the rule, and README.md beside the plugin is its definition, with the worked examples both sides test.
//
// Version jason-mark-1. The fields, in order:
//   an approval (`apr_…`): "jason-mark-1", "approval", id, operation, preview.summary,
//     A.channel, A.sender.external_id, A.sender.address,
//     preview.contact.name, preview.contact.channel, preview.contact.value,
//     A.thread.external_id, F.work_item, F.reference, F.because,
//     A.message.subject, A.message.body, A.body, A.note,
//     the count of preview.doubts in decimal, then per doubt: source, by.type, by.id, role, code, note, line
//     (A = subject.input.args, F = subject.input.follows);
//   a question (`dec_…`): "jason-mark-1", "decision", id, question,
//     the count of options in decimal, then per option: label, detail.
// Each field is a netstring over its UTF-8 bytes (`<byte length>:<bytes>,`), an absent or null field `-,`, all
// concatenated; the mark is the first 16 lowercase hex characters of the SHA-256 of those bytes. A field that holds
// anything but a string or null, a path through anything but an object, or a list that is not a list of objects,
// leaves the item with no mark: the strip then draws no deciding button for it.

import type { JasonItem as Item, JasonJson as Json } from '../types'

/** The tag every preimage starts with: a change of the rule changes it, so an old mark never matches a new one. */
export const MARK_VERSION = 'jason-mark-1'

class Unmarkable extends Error {}

const isObject = (value: unknown): value is { readonly [key: string]: Json } =>
  value !== null && typeof value === 'object' && !Array.isArray(value)

/** The value at `path`, read through objects only; undefined where the path meets null or a missing member. */
function walk(value: Json | undefined, path: readonly string[]): Json | undefined {
  let here: Json | undefined = value
  for (const name of path) {
    if (here === undefined || here === null) return undefined
    if (!isObject(here)) throw new Unmarkable()
    here = here[name]
  }
  return here
}

/** A field: a string, or null where it is absent. */
function field(value: Json | undefined, path: readonly string[]): string | null {
  const found = walk(value, path)
  if (found === undefined || found === null) return null
  if (typeof found !== 'string') throw new Unmarkable()
  return found
}

/** A list of objects, empty where it is absent. */
function list(value: Json | undefined, path: readonly string[]): readonly Json[] {
  const found = walk(value, path)
  if (found === undefined || found === null) return []
  if (!Array.isArray(found) || !found.every(isObject)) throw new Unmarkable()
  return found
}

function approvalFields(item: Item, id: string): (string | null)[] {
  const args = ['subject', 'input', 'args']
  const follows = ['subject', 'input', 'follows']
  const doubts = list(item, ['preview', 'doubts'])
  return [
    MARK_VERSION, 'approval', id, field(item, ['operation']), field(item, ['preview', 'summary']),
    field(item, [...args, 'channel']), field(item, [...args, 'sender', 'external_id']), field(item, [...args, 'sender', 'address']),
    field(item, ['preview', 'contact', 'name']), field(item, ['preview', 'contact', 'channel']), field(item, ['preview', 'contact', 'value']),
    field(item, [...args, 'thread', 'external_id']),
    field(item, [...follows, 'work_item']), field(item, [...follows, 'reference']), field(item, [...follows, 'because']),
    field(item, [...args, 'message', 'subject']), field(item, [...args, 'message', 'body']),
    field(item, [...args, 'body']), field(item, [...args, 'note']),
    String(doubts.length),
    ...doubts.flatMap(doubt => [
      field(doubt, ['source']), field(doubt, ['by', 'type']), field(doubt, ['by', 'id']), field(doubt, ['role']),
      field(doubt, ['code']), field(doubt, ['note']), field(doubt, ['line']),
    ]),
  ]
}

function decisionFields(item: Item, id: string): (string | null)[] {
  const options = list(item, ['options'])
  return [
    MARK_VERSION, 'decision', id, field(item, ['question']),
    String(options.length),
    ...options.flatMap(option => [field(option, ['label']), field(option, ['detail'])]),
  ]
}

const encoder = new TextEncoder()

/** The bytes the mark digests, or null for an item the rule cannot read whole. */
export function markPreimage(item: Item): Uint8Array | null {
  const id = item['id']
  if (typeof id !== 'string') return null
  let fields: (string | null)[]
  try {
    if (id.startsWith('apr_')) fields = approvalFields(item, id)
    else if (id.startsWith('dec_')) fields = decisionFields(item, id)
    else return null
  } catch (error) {
    if (error instanceof Unmarkable) return null
    throw error
  }
  // No spread of a letter's bytes into a call: a long body would pass the engine's limit on arguments.
  const parts = fields.flatMap(value => {
    if (value === null) return [encoder.encode('-,')]
    const bytes = encoder.encode(value)
    return [encoder.encode(`${bytes.length}:`), bytes, encoder.encode(',')]
  })
  const whole = new Uint8Array(parts.reduce((sum, part) => sum + part.length, 0))
  let at = 0
  for (const part of parts) {
    whole.set(part, at)
    at += part.length
  }
  return whole
}

const hex = (bytes: ArrayBuffer): string => [...new Uint8Array(bytes)].map(b => b.toString(16).padStart(2, '0')).join('')

/** The item's mark, or null for an item the rule cannot read whole. */
export async function markOf(item: Item): Promise<string | null> {
  const bytes = markPreimage(item)
  if (bytes === null) return null
  return hex(await crypto.subtle.digest('SHA-256', bytes)).slice(0, 16)
}

/** Whether a mark has the shape this rule makes: anything else is no mark at all. */
export const isMark = (value: unknown): value is string => typeof value === 'string' && /^[0-9a-f]{16}$/.test(value)
