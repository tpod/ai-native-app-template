import { beforeEach, describe, expect, it } from 'vitest'
import type { ChainChange, ChainStatus } from '@/api/queries'
import { setAppZone } from './app-time'
import { fold, gap, readAgainIn, recordLines, statusText, stepText, toTree, type ChainNode, type ChainStep } from './chain'
import { duration } from './relative-time'

beforeEach(() => setAppZone('UTC'))

const START = '2027-01-02T09:00:00Z'

function entry(eventType: string, aggregateId = 'a', recordName: string | null = `Record ${aggregateId}`): ChainChange['entries'][number] {
  return {
    aggregateType: 'Note',
    aggregateId,
    recordName,
    change: {
      id: 1,
      occurredAt: START,
      eventType,
      eventVersion: 1,
      payload: {},
      action: 'change_note',
      channel: 'http',
      client: null,
      executionId: 'x',
      userId: null,
      userName: null,
      agentConnectionId: null,
      agentName: null,
      reason: null,
      traceId: null,
      aggregateVersion: 1,
      overriddenRules: [],
      correlationId: 'chain',
      causationId: null,
      cause: null,
      causedBy: null,
      setOffBy: null,
      step: null,
      settingsUsed: [],
      chainChanges: 1,
      chainUnfinished: 0,
    },
  }
}

const change = (id: number, causedBy: string | null, more: Partial<ChainChange> = {}): ChainChange => ({
  id,
  executionId: `e${id}`,
  causedBy,
  occurredAt: START,
  hidden: false,
  hiddenEntries: 0,
  entries: [entry('note.changed')],
  steps: [],
  ...more,
})

const run = (state: ChainStep['state'], more: Partial<ChainStep> = {}): ChainStep => ({
  kind: 'run',
  state,
  hidden: false,
  name: 'close-after-two-weeks',
  action: 'close_note',
  runId: 'r1',
  dueAt: '2027-01-12T00:00:00Z',
  dueRule: null,
  nextAttemptAt: null,
  why: null,
  errorCode: null,
  error: null,
  endedBy: null,
  ...more,
})

const handler = (state: ChainStep['state'], more: Partial<ChainStep> = {}): ChainStep =>
  run(state, { kind: 'handler', name: 'note-mailer', action: null, runId: null, dueAt: null, ...more })

const status = (state: ChainStatus['state'], more: Partial<ChainStatus> = {}): ChainStatus => ({
  state,
  openSteps: 0,
  nextAction: null,
  nextAt: null,
  changes: 1,
  hiddenChanges: 0,
  records: 1,
  startedAt: START,
  lastChangeAt: START,
  ...more,
})

const ids = (nodes: ChainNode[]): unknown[] => nodes.map((n) => (n.followUps.length > 0 ? [n.id, ids(n.followUps)] : n.id))

describe('toTree', () => {
  it('puts a change under the one that led to it', () => {
    expect(ids(toTree([change(1, null), change(2, 'e1'), change(3, 'e2'), change(4, 'e1')]))).toEqual([['e1', [['e2', ['e3']], 'e4']]])
  })

  it('puts the steps of a change after the changes it led to', () => {
    const [root] = toTree([change(1, null, { steps: [run('planned')] }), change(2, 'e1')])

    expect(root.followUps.map((n) => [n.change?.executionId, n.step?.state])).toEqual([
      ['e2', undefined],
      [undefined, 'planned'],
    ])
  })

  it('starts with a change whose cause is not in the list', () => {
    expect(ids(toTree([change(5, 'e4'), change(6, 'e5')]))).toEqual([['e5', ['e6']]])
  })

  it('makes one node of a run and the change that says it needs attention', () => {
    const stuck = change(2, 'e1', { entries: [entry('schedule.run_needs_attention')], steps: [run('needs_attention')] })
    const [root] = toTree([change(1, null), stuck])

    expect(root.followUps).toHaveLength(1)
    expect(root.followUps[0]).toMatchObject({ id: 'e2', change: { executionId: 'e2' }, step: { state: 'needs_attention' }, followUps: [] })
  })

  it('gives steps of one change different ids', () => {
    const hidden = handler('working', { hidden: true, name: null })
    // One handler can answer two events of a change.
    const [root] = toTree([change(1, null, { steps: [handler('working'), handler('retrying'), run('planned'), hidden, hidden] })])

    expect(new Set(root.followUps.map((n) => n.id)).size).toBe(5)
  })
})

describe('fold', () => {
  const many = (count: number, more: (id: number) => Partial<ChainChange> = () => ({}), extra: ChainChange[] = []) =>
    toTree([change(1, null), ...Array.from({ length: count }, (_, i) => change(i + 2, 'e1', more(i + 2))), ...extra])[0].followUps

  it('leaves eight follow-ups as they are', () => {
    const { shown, hidden } = fold(many(8), 'e1')
    expect([shown.length, hidden]).toEqual([8, 0])
  })

  it('shows the first five of more', () => {
    const { shown, hidden } = fold(many(19), 'e1')
    expect([ids(shown), hidden]).toEqual([['e2', 'e3', 'e4', 'e5', 'e6'], 14])
  })

  it('also shows the one that leads to the opened change, and any with a step that is not over', () => {
    const followUps = many(19, (id) => (id === 15 ? { steps: [run('planned')] } : {}), [change(30, 'e12')])
    const { shown, hidden } = fold(followUps, 'e30')
    expect(shown.map((n) => n.id)).toEqual(['e2', 'e3', 'e4', 'e5', 'e6', 'e12', 'e15'])
    expect(hidden).toBe(12)
  })

  it('also shows one whose handler gave up, but not one whose run was called off', () => {
    const followUps = many(19, (id) => (id === 15 ? { steps: [handler('gave_up')] } : id === 16 ? { steps: [run('called_off')] } : {}))
    expect(fold(followUps, 'e1').shown.map((n) => n.id)).toEqual(['e2', 'e3', 'e4', 'e5', 'e6', 'e15'])
  })
})

describe('recordLines', () => {
  const lines = (...entries: ChainChange['entries']) => recordLines(change(1, null, { entries })).map(({ name, events }) => [name, events])

  it('puts the events of a record on one line, without the run that has its own row', () => {
    expect(lines(entry('note.answered'), entry('note.work_done'), entry('schedule.run_planned'))).toEqual([['Record a', 'Answered, Work done']])
  })

  it('names a planned run when nothing else happened', () => {
    expect(lines(entry('schedule.run_planned'))).toEqual([['Record a', 'Run planned']])
  })

  it('has a line for each record, and says the same event once', () => {
    expect(lines(entry('note.changed', 'a'), entry('note.closed', 'b', null), entry('note.changed', 'a'))).toEqual([
      ['Record a', 'Changed'],
      [null, 'Closed'],
    ])
  })
})

describe('stepText', () => {
  it('says what a run will do, and names a handler', () => {
    expect(stepText(run('planned'))).toBe('Close note')
    expect(stepText(run('done', { action: null }))).toBe('Close after two weeks')
    expect(stepText(handler('working'))).toBe('Note mailer')
    expect(stepText(handler('working', { hidden: true, name: null }))).toBe("A step you don't have access to")
  })
})

describe('statusText', () => {
  const words = (s: ChainStatus, steps: ChainStep[] = [], overdue = false) => {
    const { title, text, tone } = statusText(s, [change(1, null, { steps })], overdue)
    return [title, text, tone]
  }
  const waiting = status('waiting', { openSteps: 1, nextAction: 'close_note', nextAt: '2027-01-12T00:00:00Z' })

  it('says what a chain waits for', () => {
    expect(words(waiting)).toEqual(['Waiting until Jan 12, 2027', 'Then: close note.', 'neutral'])
    expect(words(waiting, [], true)).toEqual(['Overdue', 'Starts soon.', 'warning'])
    expect(words(status('waiting', { openSteps: 1 }))).toEqual(['Waiting', "Something is planned that you don't have access to.", 'neutral'])
  })

  it('says how many follow-ups have not run, without the planned ones', () => {
    expect(words(status('working', { openSteps: 1 }))).toEqual(['Working', '1 follow-up has not run yet.', 'neutral'])
    expect(words(status('working', { openSteps: 3 }), [handler('working'), handler('retrying'), run('planned')])[1]).toBe('2 follow-ups have not run yet.')
  })

  it('says when a follow-up is tried again', () => {
    const again = status('working', { openSteps: 1, nextAt: '2027-01-02T14:05:00Z' })
    expect(words(again)[1]).toBe('1 follow-up is tried again at 2:05 PM.')
    expect(words(again, [], true)).toEqual(['Working', '1 follow-up is tried again soon.', 'neutral'])
  })

  it('says that a chain is paused', () => {
    expect(words(status('paused', { openSteps: 1, nextAction: 'close_note' }))).toEqual(['Paused', 'Nothing starts until the record is resumed.', 'neutral'])
  })

  it('says what needs attention', () => {
    expect(words(status('needs_attention', { openSteps: 1, nextAction: 'close_note' }), [run('needs_attention')])).toEqual([
      'Needs attention',
      '“Close note” did not run. A person has to decide.',
      'warning',
    ])
    expect(words(status('needs_attention', { openSteps: 1 }), [run('needs_attention', { hidden: true, action: null })])[1]).toBe(
      'A planned step did not run. A person has to decide.',
    )
    expect(words(status('needs_attention'), [handler('gave_up')])[1]).toBe('A follow-up failed and is not tried again.')
    // On a page that is not loaded, it can be a run or a handler.
    expect(words(status('needs_attention', { openSteps: 1 }))[1]).toBe('A step did not succeed and is not tried again.')
  })

  it('says how a chain ended', () => {
    expect(words(status('finished'))).toEqual(['Finished', 'Nothing more will follow.', 'success'])
    expect(words(status('finished'), [run('called_off')])[1]).toBe('The planned step was called off.')
    expect(words(status('finished'), [run('moved')])[1]).toBe('The planned step continues in another chain.')
  })

  it('counts changes, records and time', () => {
    const counts = (s: ChainStatus) => statusText(s, [], false).counts
    expect(counts(status('finished', { changes: 3, records: 2, lastChangeAt: '2027-01-16T18:00:00Z' }))).toBe('3 changes on 2 records, over 14 days')
    expect(counts(status('waiting', { openSteps: 1 }))).toBe('1 change on 1 record so far')
    expect(counts(status('waiting', { openSteps: 1, changes: 3, hiddenChanges: 1 }))).toBe("3 changes on 1 record so far, 1 you can't see")
    expect(counts(status('finished'))).toBe('1 change on 1 record')
  })
})

describe('readAgainIn', () => {
  const now = Date.parse(START)
  const inMs = (state: ChainStatus['state'], ...steps: ChainStep[]) => readAgainIn(status(state), [change(1, null, { steps })], now)
  const retryAt = (ms: number) => handler('retrying', { nextAttemptAt: new Date(now + ms).toISOString() })

  it('does not read again when only an event can change the chain', () => {
    expect(inMs('waiting', run('planned'))).toBe(false)
    expect(inMs('needs_attention', handler('gave_up'))).toBe(false)
    expect(readAgainIn(null, [], now)).toBe(false)
  })

  it('reads again after the date of a run, which can end or fail without an event', () => {
    const dueIn = (ms: number) => run('planned', { dueAt: new Date(now + ms).toISOString() })
    expect(inMs('waiting', dueIn(60_000))).toBe(70_000)
    expect(inMs('waiting', dueIn(-1000))).toBe(30_000)
    expect(inMs('waiting', run('planned', { dueAt: START, nextAttemptAt: new Date(now + 60_000).toISOString() }))).toBe(70_000)
    expect(inMs('waiting', dueIn(-1000), run('planned', { hidden: true, dueAt: null }))).toBe(30_000)
    expect(inMs('paused', run('paused', { dueAt: START }))).toBe(false)
    expect(inMs('working', dueIn(-1000), handler('working'))).toBe(2000)
  })

  it('reads again soon while a handler works, also one on a page that is not loaded', () => {
    expect(inMs('working', handler('working'), retryAt(10_000))).toBe(2000)
    expect(inMs('working')).toBe(2000)
  })

  it('reads again at the next try, but not too often and not too late', () => {
    expect(inMs('working', retryAt(10_000))).toBe(10_000)
    expect(inMs('working', retryAt(3_600_000))).toBe(60_000)
    expect(inMs('working', retryAt(-5000))).toBe(2000)
    expect(inMs('needs_attention', handler('gave_up'), retryAt(10_000))).toBe(10_000)
  })

  it('uses the time in the status for a step on a page that is not loaded', () => {
    const at = (state: ChainStatus['state'], ms: number) =>
      readAgainIn(status(state, { nextAt: new Date(now + ms).toISOString() }), [change(1, null)], now)
    expect(at('waiting', 60_000)).toBe(70_000)
    expect(at('waiting', -1000)).toBe(30_000)
    expect(at('working', 10_000)).toBe(10_000)
  })

  it('takes the earlier of a try and a run', () => {
    const late = run('planned', { dueAt: new Date(now - 1000).toISOString() })
    expect(inMs('working', retryAt(3_600_000), late)).toBe(30_000)
    expect(inMs('working', retryAt(10_000), late)).toBe(10_000)
  })
})

describe('gap', () => {
  it('says how long after its cause a change came', () => {
    expect(gap(START, '2027-01-02T09:00:01Z')).toEqual({ text: '1 second later', long: false })
    expect(gap(START, '2027-01-16T18:00:00Z')).toEqual({ text: '14 days later', long: true })
    expect(gap(START, '2027-01-02T10:00:00Z')).toEqual({ text: '1 hour later', long: true })
    expect(gap(START, START)).toEqual({ text: 'At once', long: false })
  })
})

describe('duration', () => {
  it('uses the largest unit that fits', () => {
    expect([1000, 90_000, 7_200_000, 14.4 * 86_400_000].map(duration)).toEqual(['1 second', '2 minutes', '2 hours', '14 days'])
  })
})
