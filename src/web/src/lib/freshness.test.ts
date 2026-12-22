import { environmentManager, QueryObserver, type QueryClient } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { CacheMeta } from '@/api/queries'
import { FRESH_MS } from './cache-config'
import { createFreshness, type Freshness } from './freshness'
import { createQueryClient } from './query-client'

const list = ['User', 'list', 'list_users', {}]
const item = (id: string) => ['User', 'item', id, 'get_user']
const bob = (version: number) => ({ type: 'User', id: 'bob', version })

let client: QueryClient
let freshness: Freshness
const stops: (() => void)[] = []

const after = (ms: number, value: unknown) => new Promise((resolve) => setTimeout(() => resolve(value), ms))
const isStale = (key: unknown[]) => client.getQueryState(key)?.isInvalidated

/** Keeps a query on screen, and waits for its data. */
async function show(queryKey: unknown[], meta?: CacheMeta) {
  const queryFn = vi.fn(() => Promise.resolve('data'))
  stops.push(new QueryObserver(client, { queryKey, queryFn, meta }).subscribe(() => {}))
  await vi.advanceTimersByTimeAsync(0)
  expect(queryFn).toHaveBeenCalledTimes(1)
  return queryFn
}

beforeEach(() => {
  vi.useFakeTimers()
  client = createQueryClient((query) => freshness.staleTime(query))
  freshness = createFreshness(client)
  freshness.connected(true)
})

afterEach(() => {
  for (const stop of stops.splice(0)) stop()
  client.clear()
  vi.useRealTimers()
})

describe('on screen', () => {
  // Without a window, TanStack Query takes this for a server and sets no timers.
  const isServer = environmentManager.isServer()
  beforeEach(() => environmentManager.setIsServer(() => false))
  afterEach(() => environmentManager.setIsServer(() => isServer))

  it('reads data again once it is no longer fresh, in case a hint was missed', async () => {
    const read = await show(item('bob'))
    await vi.advanceTimersByTimeAsync(FRESH_MS - 1000)
    expect(read).toHaveBeenCalledTimes(1)

    await vi.advanceTimersByTimeAsync(1000)

    expect(read).toHaveBeenCalledTimes(2)
  })

  it.each([[['preview', 'grant_role', 'bob']], [['session']], [['app', 'list_rules', {}]]])('leaves %j as it is', async (key) => {
    const read = await show(key)

    await vi.advanceTimersByTimeAsync(2 * FRESH_MS)

    expect(read).toHaveBeenCalledTimes(1)
  })
})

describe('hinted', () => {
  it('makes the record, the lists of its type and queries that also show the type stale', async () => {
    client.setQueryData(item('bob'), 'data')
    client.setQueryData(list, 'data')
    await show(['Project', 'item', 'p1', 'get_history'], { alsoShows: ['User'] }).then(() => stops.pop()?.())

    await freshness.hinted([bob(2)])

    expect(isStale(item('bob'))).toBe(true)
    expect(isStale(list)).toBe(true)
    expect(isStale(['Project', 'item', 'p1', 'get_history'])).toBe(true)
  })

  it('leaves other records, other types, app data, previews and the session alone', async () => {
    const others = [item('carol'), ['Project', 'list', 'list_projects', {}], ['app', 'list_rules', {}], ['preview', 'grant_role', 'bob'], ['session']]
    for (const key of others) client.setQueryData(key, 'data')

    await freshness.hinted([bob(2)])

    for (const key of others) expect(isStale(key), JSON.stringify(key)).toBe(false)
  })

  it('refetches what is on screen only', async () => {
    const onScreen = await show(list)
    const left = await show(item('bob'))
    stops.pop()?.()

    await freshness.hinted([bob(2)])

    expect(onScreen).toHaveBeenCalledTimes(2)
    expect(left).toHaveBeenCalledTimes(1)
  })

  it('does not trust the answer of a request that was already running, also off screen', async () => {
    void client.prefetchQuery({ queryKey: item('bob'), queryFn: () => after(100, 'old') })

    void freshness.hinted([bob(2)])
    await vi.advanceTimersByTimeAsync(100)

    expect(client.getQueryData(item('bob'))).toBe('old')
    expect(isStale(item('bob'))).toBe(true)
  })

  it('does nothing for a version that is already applied', async () => {
    const onScreen = await show(list)

    await freshness.hinted([bob(3)])
    await freshness.hinted([bob(3)])
    await freshness.hinted([bob(2)])

    expect(onScreen).toHaveBeenCalledTimes(2)
  })

  it('reads the session again for the own user only', async () => {
    client.setQueryData(['session'], { user: { id: 'alice' } })
    await freshness.hinted([bob(2)])
    expect(isStale(['session'])).toBe(false)

    await freshness.hinted([{ type: 'User', id: 'alice', version: 2 }])

    expect(isStale(['session'])).toBe(true)
  })
})

describe('executed', () => {
  it('applies although its echo came first', async () => {
    const onScreen = await show(list)

    await freshness.hinted([bob(2)])
    await freshness.executed([bob(2)])

    expect(onScreen).toHaveBeenCalledTimes(3)
  })

  it('makes its echo do nothing', async () => {
    const onScreen = await show(list)

    await freshness.executed([bob(2)])
    await freshness.hinted([bob(2)])

    expect(onScreen).toHaveBeenCalledTimes(2)
  })
})

describe('reset and started', () => {
  it('forget the versions', async () => {
    const onScreen = await show(list)
    await freshness.hinted([bob(2)])

    await freshness.reset(false)
    await freshness.hinted([bob(2)])

    expect(onScreen).toHaveBeenCalledTimes(4)
  })

  it('make everything stale', async () => {
    client.setQueryData(item('bob'), 'data')

    await freshness.started()

    expect(isStale(item('bob'))).toBe(true)
  })
})

describe('staleTime', () => {
  const minutes = (n: number) => n * 60_000

  it('is ten minutes while the page follows the stream', () => {
    expect(freshness.staleTime({ queryKey: list })).toBe(minutes(10))
  })

  it('is nothing before the first hello', () => {
    expect(createFreshness(client).staleTime({ queryKey: list })).toBe(0)
  })

  it('becomes nothing ten seconds after the connection was lost', () => {
    freshness.connected(false)
    vi.advanceTimersByTime(9_999)
    // Another failed attempt does not start the ten seconds again.
    freshness.connected(false)
    expect(freshness.staleTime({ queryKey: list })).toBe(minutes(10))

    vi.advanceTimersByTime(1)
    expect(freshness.staleTime({ queryKey: list })).toBe(0)

    freshness.connected(true)
    expect(freshness.staleTime({ queryKey: list })).toBe(minutes(10))
  })

  it.each(['session', 'preview', 'app'])('is always nothing for %s', (name) => {
    expect(freshness.staleTime({ queryKey: [name] })).toBe(0)
  })
})

describe('changedSince', () => {
  it('sees a hint, an own change and a reset after the mark, and nothing before it', async () => {
    await freshness.hinted([bob(2)])
    const mark = freshness.mark()
    expect(freshness.changedSince(mark, 'User', 'bob')).toBe(false)

    await freshness.hinted([bob(3)])
    expect(freshness.changedSince(mark, 'User', 'bob')).toBe(true)
    expect(freshness.changedSince(mark, 'User', 'carol')).toBe(false)

    await freshness.executed([{ type: 'User', id: 'carol', version: 2 }])
    expect(freshness.changedSince(mark, 'User', 'carol')).toBe(true)

    const later = freshness.mark()
    await freshness.reset(false)
    expect(freshness.changedSince(later, 'User', 'bob')).toBe(true)
  })
})

describe('onStale', () => {
  it('names what became stale off screen, once it can be loaded again', async () => {
    const listener = vi.fn()
    freshness.onStale(listener)
    await show(list)
    void client.prefetchQuery({ queryKey: item('bob'), queryFn: () => after(100, 'old') })

    void freshness.hinted([bob(2)])
    await vi.advanceTimersByTimeAsync(99)
    expect(listener).not.toHaveBeenCalled()
    await vi.advanceTimersByTimeAsync(1)

    expect(listener).toHaveBeenCalledTimes(1)
    expect(listener.mock.calls[0][0].queryKey).toEqual(item('bob'))
  })
})
