import type { components } from '@/api/schema'
import { formatDate, formatMoment } from '@/lib/app-time'
import type { FieldWords } from '@/lib/change-labels'
import { sentence } from '@/lib/labels'

export type Change = Omit<components['schemas']['Change'], 'before' | 'after'> & { before: unknown; after: unknown }
export type SideEffect = Omit<components['schemas']['SideEffect'], 'payload'> & { payload: unknown }

/** Without `before` there was nothing yet; without `after` it goes away. */
export type ReadableChange = { label: string; before?: string; after?: string }

const ID = /(^i|I)d$/
const MOMENT = /^\d{4}-\d\d-\d\dT\d\d:\d\d(:\d\d(\.\d+)?)?(Z|[+-]\d\d:\d\d)$/
const DATE = /^\d{4}-\d\d-\d\d$/

/** The changes of a preview as a person reads them. Ids say nothing to them, so of those only that they change. */
export function readableChanges(changes: Change[], words: Record<string, Record<string, FieldWords>>): ReadableChange[] {
  return changes.flatMap(({ entity, field, op, before, after }): ReadableChange[] => {
    const own = words[entity]?.[field]
    if (own?.hidden) return []
    // The groups are made of ids too. Something new always has some, and who gains or loses it is in the summary.
    if (field === 'accessGroups') return op === 'modified' ? [{ label: own?.label ?? 'Who can see it', after: 'Changed' }] : []
    if (ID.test(field)) {
      if (op !== 'modified') return []
      return [{ label: own?.label ?? nameOf(field.replace(ID, '') || field), after: isNothing(after) ? 'Removed' : 'Changed' }]
    }
    const label = own?.label ?? nameOf(field)
    const say = (value: unknown) => (own?.say && !isNothing(value) ? own.say(value) : inWords(value, own?.values))
    if (op === 'added') return isNothing(after) ? [] : [{ label, after: say(after) }]
    if (op === 'deleted') return isNothing(before) ? [] : [{ label, before: say(before) }]
    // Words that sum a value up can be the same for two values. The review must not hide that something changes.
    if (own?.say && say(before) === say(after)) return [{ label, before: inWords(before), after: inWords(after) }]
    return [{ label, before: say(before), after: say(after) }]
  })
}

const nameOf = (field: string) => sentence(field.replaceAll('.', '_'))

const isNothing = (value: unknown) => value === null || value === undefined || value === '' || (Array.isArray(value) && value.length === 0)

function inWords(value: unknown, words: Record<string, string> = {}): string {
  if (isNothing(value)) return 'None'
  if (Array.isArray(value)) return value.map((item) => inWords(item, words)).join(', ')
  if (typeof value === 'object') return JSON.stringify(value)
  const text = String(value)
  if (Object.hasOwn(words, text)) return words[text]
  return typeof value === 'boolean' ? (value ? 'Yes' : 'No') : textInWords(text)
}

/** A moment in the zone of the app, a day as a day, and any other text as it is. */
export function textInWords(text: string) {
  if (MOMENT.test(text)) return formatMoment(text)
  if (DATE.test(text)) return formatDate(text)
  return text
}

const WEBHOOK = 'webhook:'

/** The ids of the webhook subscriptions that get an event, each once. */
export const webhookIds = (effects: SideEffect[]) => [
  ...new Set(effects.flatMap((effect) => effect.subscribers.filter((s) => s.startsWith(WEBHOOK)).map((s) => s.slice(WEBHOOK.length)))),
]
