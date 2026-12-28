import { describe, expect, it } from 'vitest'
import type { QueryResult } from '@/api/actions'
import { changedBy } from './changed-by'

type Entry = QueryResult<'list_activity'>[number]

const now = Date.parse('2026-01-02T03:04:05Z')
const entry = (aggregateId: string, change: Partial<Entry['change']>): Entry =>
  ({
    aggregateType: 'Note',
    aggregateId,
    recordName: null,
    change: { id: 1, channel: 'http', userId: 'bob', userName: 'bob', payload: {}, occurredAt: '2026-01-02T03:04:00Z', ...change } as Entry['change'],
  })
const names = (entries: Entry[], idKey?: string) => Object.fromEntries(changedBy(['1', '2'], entries, { userId: 'me', now, idKey }))

describe('changedBy', () => {
  it('names a person, their agent and the system', () => {
    expect(names([entry('1', {})])).toEqual({ '1': 'bob' })
    expect(names([entry('1', { channel: 'mcp' })])).toEqual({ '1': "bob's agent" })
    expect(names([entry('1', { channel: 'in_process', userId: null, userName: null })])).toEqual({ '1': 'The system' })
    expect(names([entry('1', { channel: 'mcp', userId: null, userName: null })])).toEqual({ '1': 'An agent' })
  })

  it('says nothing about what the user did, but names their agent', () => {
    expect(names([entry('1', { userId: 'me' })])).toEqual({})
    expect(names([entry('1', { userId: 'me', channel: 'mcp' })])).toEqual({ '1': 'Your agent' })
  })

  it('names a connected agent, on any channel, and whom it works for', () => {
    expect(names([entry('1', { channel: 'mcp', agentName: 'Laptop' })])).toEqual({ '1': 'Laptop, for bob' })
    expect(names([entry('1', { userId: 'me', agentName: 'Laptop' })])).toEqual({ '1': 'Laptop' })
  })

  it('takes the newest change of each row, and none of other rows', () => {
    expect(names([entry('1', {}), entry('1', { userName: 'carol' }), entry('3', {})])).toEqual({ '1': 'bob' })
  })

  it('finds the rows inside a record by an id in the change', () => {
    expect(names([entry('9', { payload: { taskId: '2' } }), entry('9', { payload: null })], 'taskId')).toEqual({ '2': 'bob' })
  })

  it('leaves out a change from long ago: something else marked the row', () => {
    expect(names([entry('1', { occurredAt: '2026-01-02T02:00:00Z' })])).toEqual({})
  })
})
