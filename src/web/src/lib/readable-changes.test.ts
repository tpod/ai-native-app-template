import { describe, expect, it } from 'vitest'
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

  it('uses the words of the field, also for each value of a list', () => {
    expect(lines(change({ entity: 'Lamp', field: 'on', before: false, after: [true, false] }))).toEqual([
      { label: 'Light', before: 'Off', after: 'Lit, Off' },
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
})

describe('webhookIds', () => {
  it('finds each webhook once, and no handler', () => {
    const effect = (...subscribers: string[]) => ({ event: 'E', eventType: 'a.b', payload: null, subscribers })
    expect(webhookIds([effect('webhook:1', 'handler:mail'), effect('webhook:2', 'webhook:1')])).toEqual(['1', '2'])
  })
})
