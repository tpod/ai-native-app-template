import { QueryObserver, type QueryClient } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineRecord } from '@/api/queries'
import { createFreshness, type Freshness } from './freshness'
import { createPrefetcher, type AnyQuery, type Prefetcher } from './prefetch'
import { createQueryClient } from './query-client'

type User = { id: string; name: string }

/** Every answer takes this long. */
const ANSWER_MS = 100
const page = {}

let client: QueryClient
let freshness: Freshness
let prefetcher: Prefetcher
let unattended: boolean
let stops: (() => void)[]

const answer = <T>(value: T) => new Promise<T>((resolve) => setTimeout(() => resolve(value), ANSWER_MS))
const read = vi.fn((id: string) => answer<User>({ id, name: 'one' }))
const readMany = vi.fn((ids: string[]) => answer<User[]>(ids.map((id) => ({ id, name: 'many' }))))
const single = defineRecord('User', 'list_users', read)
const batch = { ...single, readMany }

const dataOf = (id: string) => client.getQueryData<User>(single.query(id).queryKey)
const passes = (ms: number) => vi.advanceTimersByTimeAsync(ms)
const changed = (id: string, version: number) => freshness.hinted([{ type: 'User', id, version }])
const ids = (n: number) => Array.from({ length: n }, (_, i) => `${i}`)

/** Opens the page of a record. */
function open(id: string) {
  const observer = new QueryObserver(client, single.query(id))
  stops.push(observer.subscribe(() => {}))
}

/** Queries that note their name when they start. */
function named(...names: string[]) {
  const started: string[] = []
  const queries = names.map(
    (name): AnyQuery => ({
      queryKey: ['User', 'list', name],
      queryFn: () => {
        started.push(name)
        return answer(name)
      },
    }),
  )
  return { started, queries }
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.clearAllMocks()
  stops = []
  unattended = false
  client = createQueryClient((query) => freshness.staleTime(query))
  freshness = createFreshness(client)
  freshness.connected(true)
  prefetcher = createPrefetcher(client, freshness, () => unattended)
})

afterEach(() => {
  for (const stop of stops) stop()
  client.clear()
  vi.useRealTimers()
})

describe('now and later', () => {
  it('run two at a time, in the order asked, and now does not wait', async () => {
    const { started, queries } = named('a', 'b', 'c')
    const pointed = named('pointed')

    prefetcher.later(page, queries)
    await passes(0)
    expect(started).toEqual(['a', 'b'])
    prefetcher.now(pointed.queries[0])
    await passes(0)
    expect(pointed.started).toEqual(['pointed'])
    await passes(ANSWER_MS)

    expect(started).toEqual(['a', 'b', 'c'])
  })

  it('do not load again what is fresh', async () => {
    prefetcher.now(single.query('a'))
    await passes(ANSWER_MS)

    prefetcher.now(single.query('a'))
    prefetcher.later(page, [single.query('a')])
    await passes(ANSWER_MS)

    expect(read).toHaveBeenCalledTimes(1)
  })

  it('share their request with a page that opens the record meanwhile', async () => {
    prefetcher.now(single.query('a'))
    await passes(10)
    open('a')
    await passes(ANSWER_MS)

    expect(read).toHaveBeenCalledTimes(1)
    expect(dataOf('a')).toEqual({ id: 'a', name: 'one' })
  })

  it('load nothing while changes would not reach the page', async () => {
    freshness.connected(false)
    await passes(10_000)

    prefetcher.now(single.query('a'))
    prefetcher.later(page, [single.query('b')])
    prefetcher.details(page, batch, ['c'])
    await passes(ANSWER_MS)

    expect(read).not.toHaveBeenCalled()
    expect(readMany).not.toHaveBeenCalled()
  })

  it('load only what the user points at when nobody seems to be there', async () => {
    unattended = true

    prefetcher.later(page, [single.query('b')])
    prefetcher.details(page, single, ['c'])
    prefetcher.now(single.query('a'))
    await passes(ANSWER_MS)

    expect(read.mock.calls).toEqual([['a']])
  })

  it('go on after one that failed', async () => {
    read.mockRejectedValueOnce(new Error('down')).mockRejectedValueOnce(new Error('down'))

    prefetcher.later(page, ['a', 'b', 'c'].map(single.query))
    await passes(5000)

    expect(dataOf('c')).toBeDefined()
  })
})

describe('leave', () => {
  it('drops what waits, keeps what runs, and leaves other scopes alone', async () => {
    const mine = named('a', 'b', 'c')
    const other = named('other')
    prefetcher.later(page, mine.queries)
    prefetcher.later({}, other.queries)
    await passes(0)

    prefetcher.leave(page)
    await passes(ANSWER_MS * 2)

    expect(mine.started).toEqual(['a', 'b'])
    expect(client.getQueryData(['User', 'list', 'a'])).toBe('a')
    expect(other.started).toEqual(['other'])
  })
})

describe('details', () => {
  it('uses one request when the definition can read many, and one each when it cannot', async () => {
    prefetcher.details(page, batch, ids(3))
    prefetcher.details({}, single, ['x', 'y'])
    await passes(ANSWER_MS * 3)

    expect(readMany.mock.calls).toEqual([[ids(3)]])
    expect(read.mock.calls).toEqual([['x'], ['y']])
  })

  it('asks for at most 100 at a time', async () => {
    prefetcher.details(page, batch, ids(101))
    await passes(ANSWER_MS)

    expect(readMany.mock.calls.map(([asked]) => asked.length)).toEqual([100, 1])
  })

  it('stores a record as a page would, so a change finds it and refetches it', async () => {
    prefetcher.details(page, batch, ['a'])
    await passes(ANSWER_MS)
    open('a')
    await passes(ANSWER_MS)
    expect(dataOf('a')).toEqual({ id: 'a', name: 'many' })
    expect(read).not.toHaveBeenCalled()
    expect(client.getQueryCache().find({ queryKey: single.query('a').queryKey })?.meta?.viewed).toBe(true)

    void changed('a', 2)
    await passes(ANSWER_MS)

    expect(dataOf('a')).toEqual({ id: 'a', name: 'one' })
  })

  it('leaves out what is fresh or on its way', async () => {
    prefetcher.now(single.query('fresh'))
    await passes(ANSWER_MS)
    prefetcher.now(single.query('running'))

    prefetcher.details(page, batch, ['fresh', 'running', 'a'])
    await passes(ANSWER_MS)

    expect(readMany.mock.calls).toEqual([[['a']]])
  })

  it.each([
    ['the record changed', () => changed('a', 2)],
    ['everything was reset', () => freshness.reset(false)],
  ])('does not store an answer when %s meanwhile', async (_, happens) => {
    prefetcher.details(page, batch, ['a', 'b'])
    await passes(10)
    await happens()
    await passes(ANSWER_MS)

    expect(dataOf('a')).toBeUndefined()
  })

  it('does not store an answer when another type that the record shows changed meanwhile', async () => {
    const withTeam = { ...defineRecord('User', 'list_users', read, { alsoShows: ['Team'] }), readMany }
    prefetcher.details(page, withTeam, ['a'])
    await passes(10)
    await freshness.hinted([{ type: 'Team', id: 't', version: 2 }])
    await passes(ANSWER_MS)
    expect(dataOf('a')).toBeUndefined()

    prefetcher.details({}, withTeam, ['b'])
    await passes(ANSWER_MS)
    expect(dataOf('b')).toEqual({ id: 'b', name: 'many' })
  })

  it('does not replace what a page has loaded or is loading meanwhile', async () => {
    prefetcher.details(page, batch, ['a', 'b'])
    await passes(10)
    read.mockResolvedValueOnce({ id: 'a', name: 'one' })
    open('a')
    await passes(ANSWER_MS - 20)
    open('b')
    await passes(ANSWER_MS)

    expect(dataOf('a')?.name).toBe('one')
    expect(dataOf('b')?.name).toBe('one')
  })

  it('ignores ids that are missing from the answer, and a request that fails', async () => {
    readMany.mockResolvedValueOnce([]).mockRejectedValueOnce(new Error('down'))

    prefetcher.details(page, batch, ['gone'])
    prefetcher.details({}, batch, ['a'])
    await passes(ANSWER_MS)

    expect(dataOf('gone')).toBeUndefined()
    expect(dataOf('a')).toBeUndefined()
  })

  it('loads a record that keeps changing once per five seconds, and then the newest', async () => {
    prefetcher.details(page, batch, ['a'])
    for (let version = 2; version < 6; version++) {
      await passes(1000)
      await changed('a', version)
      prefetcher.details(page, batch, ['a'])
    }
    expect(readMany).toHaveBeenCalledTimes(1)

    await passes(1000 + ANSWER_MS)

    expect(readMany).toHaveBeenCalledTimes(2)
    expect(client.getQueryState(single.query('a').queryKey)?.isInvalidated).toBe(false)
    await passes(20_000)
    expect(readMany).toHaveBeenCalledTimes(2)
  })

  it('does not ask again for a record while a slow request for it runs, and does when that did not bring it', async () => {
    readMany.mockImplementationOnce(() => new Promise((resolve) => setTimeout(() => resolve([]), 8000)))
    prefetcher.details(page, batch, ['a'])
    await passes(6000)

    prefetcher.details(page, batch, ['a'])
    prefetcher.details({}, batch, ['a'])
    await passes(1000)
    expect(readMany).toHaveBeenCalledTimes(1)

    await passes(5000)
    expect(dataOf('a')?.name).toBe('many')
  })

  it('does not ask again after its list is gone', async () => {
    prefetcher.details(page, batch, ['a'])
    await passes(1000)
    await changed('a', 2)
    prefetcher.details(page, batch, ['a'])

    prefetcher.leave(page)
    await passes(20_000)

    expect(readMany).toHaveBeenCalledTimes(1)
  })
})
