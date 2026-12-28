import { describe, expect, it } from 'vitest'
import { formatDate, formatMoment, setAppZone } from './app-time'
import { readableChanges, webhookIds, type Change } from './readable-changes'

const change = (over: Partial<Change>): Change => ({ entity: 'Thing', id: '1', op: 'modified', field: 'name', before: 'Old', after: 'New', ...over })
const lines = (...changes: Change[]) => readableChanges(changes, { Lamp: { on: { label: 'Light', values: { false: 'Off', true: 'Lit' } } } })

describe('readableChanges', () => {
  it('names the field and gives both values', () => {
    expect(lines(change({ field: 'dueDate.value' }))).toEqual([{ label: 'Due date value', before: 'Old', after: 'New' }])
  })

  it('says yes and no, and none for nothing', () => {
    expect(lines(change({ before: false, after: true }), change({ before: null, after: [] }), change({ before: ['a', 'b'], after: 3 }))).toEqual([
      { label: 'Name', before: 'No', after: 'Yes' },
      { label: 'Name', before: 'None', after: 'None' },
      { label: 'Name', before: 'a, b', after: '3' },
    ])
  })

  it('says a moment in the time zone of the app, and a day as a day', () => {
    setAppZone('Europe/London')
    expect(lines(change({ before: '2026-07-09T09:00:00.0000000Z', after: '2026-07-09T23:00:00Z' }))).toEqual([
      { label: 'Name', before: formatMoment('2026-07-09T09:00:00Z'), after: formatMoment('2026-07-09T23:00:00Z') },
    ])
    expect(lines(change({ op: 'added', before: null, after: '2026-07-09' }))).toEqual([{ label: 'Name', after: formatDate('2026-07-09') }])
    expect(lines(change({ op: 'added', before: null, after: '2026-07-09 at noon' }))).toEqual([{ label: 'Name', after: '2026-07-09 at noon' }])
  })

  it('uses the words of the field, also for each value of a list', () => {
    expect(lines(change({ entity: 'Lamp', field: 'on', before: false, after: [true, false] }))).toEqual([
      { label: 'Light', before: 'Off', after: 'Lit, Off' },
    ])
  })

  it('lets a field say its value itself, but not that there is none', () => {
    const labels = { Thing: { name: { say: (value: unknown) => `<${value}>` } } }
    expect(readableChanges([change({ before: null })], labels)).toEqual([{ label: 'Name', before: 'None', after: '<New>' }])
  })

  it('tells a field the other value too, so its words can say the difference', () => {
    const labels = { Thing: { name: { say: (value: unknown, other: unknown) => `${value}, not ${other}` } } }
    expect(readableChanges([change({})], labels)).toEqual([{ label: 'Name', before: 'Old, not New', after: 'New, not Old' }])
  })

  it('leaves out a hidden field', () => {
    expect(readableChanges([change({ field: 'input' }), change({})], { Thing: { input: { hidden: true } } })).toEqual([
      { label: 'Name', before: 'Old', after: 'New' },
    ])
  })

  it('has only the new values of something added, and only the old ones of something deleted', () => {
    expect(lines(change({ op: 'added', before: null }), change({ op: 'added', before: null, after: null }))).toEqual([{ label: 'Name', after: 'New' }])
    expect(lines(change({ op: 'deleted', after: null }))).toEqual([{ label: 'Name', before: 'Old' }])
  })

  it('leaves out the ids of something added, and says that a reference changed', () => {
    expect(lines(change({ op: 'added', field: 'id' }), change({ op: 'added', field: 'ownerId' }))).toEqual([])
    expect(lines(change({ field: 'ownerId', before: 'a', after: 'b' }))).toEqual([{ label: 'Owner', after: 'Changed' }])
    expect(lines(change({ field: 'ownerId', before: 'a', after: null }))).toEqual([{ label: 'Owner', after: 'Removed' }])
  })

  it('says that access changed, and never to which groups', () => {
    const groups = { field: 'accessGroups', before: ['team:1'], after: ['team:1', 'user:2'] }
    expect(lines(change(groups))).toEqual([{ label: 'Who can see it', after: 'Changed' }])
    expect(lines(change({ ...groups, op: 'added', before: null }))).toEqual([])
  })
})

describe('webhookIds', () => {
  it('finds each webhook once, and no handler', () => {
    const effect = (...subscribers: string[]) => ({ event: 'E', eventType: 'a.b', payload: null, subscribers })
    expect(webhookIds([effect('webhook:1', 'handler:mail'), effect('webhook:2', 'webhook:1')])).toEqual(['1', '2'])
  })
})
