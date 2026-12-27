import { QueryObserver, type Query, type QueryClient, type QueryKey } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { settingsOf } from '@/api/queries'
import { createFreshness, type Freshness } from './freshness'
import { createQueryClient } from './query-client'
import { keepRecentFresh } from './recent'

let client: QueryClient
let freshness: Freshness
let visible: boolean
let show: () => void
let recent: ReturnType<typeof keepRecentFresh>
let version: number

const asked = vi.fn<(name: string) => void>()
const passes = (ms: number) => vi.advanceTimersByTimeAsync(ms)

/** A query whose requests are noted by `name`. */
const query = (queryKey: QueryKey, name: string, viewed = true) => ({
  queryKey,
  meta: { viewed },
  queryFn: async () => {
    asked(name)
    return name
  },
})
const record = (id: string) => query(['User', 'item', id, 'get_user'], id)
const list = (type: string, search = '') => query([type, 'list', 'list_all', { search }], `${type} ${search}`.trim())

/** Opens a page with this query, and leaves it. */
async function visit(options: ReturnType<typeof query>) {
  const leave = new QueryObserver(client, options).subscribe(() => {})
  await passes(0)
  leave()
}

/** A change to one record, after which `asked` holds what was asked for because of it. */
async function change(id: string, type = 'User') {
  asked.mockClear()
  await freshness.hinted([{ type, id, version: ++version }])
  await passes(0)
}
const names = () => asked.mock.calls.map(([name]) => name)

beforeEach(() => {
  vi.useFakeTimers()
  asked.mockClear()
  visible = true
  version = 1
  client = createQueryClient((q) => freshness.staleTime(q))
  freshness = createFreshness(client)
  freshness.connected(true)
  recent = keepRecentFresh(client, freshness, {
    isVisible: () => visible,
    onVisible: (listener) => {
      show = () => {
        visible = true
        listener()
      }
      return () => {}
    },
  })
})

afterEach(() => {
  recent.stop()
  client.clear()
  vi.useRealTimers()
})

describe('keepRecentFresh', () => {
  it('refetches a record that was opened and left when it changes', async () => {
    await visit(record('a'))
    await visit(record('b'))

    await change('a')

    expect(names()).toEqual(['a'])
    expect(client.getQueryState(record('a').queryKey)?.isInvalidated).toBe(false)
  })

  it('keeps the last 20 records and the last 5 lists, across types', async () => {
    for (let i = 0; i < 6; i++) await visit(list(i % 2 ? 'User' : 'Project', `${i}`))
    for (let i = 0; i < 21; i++) await visit(record(`${i}`))

    await change('0')
    expect(names()).toEqual(['User 1', 'User 3', 'User 5'])
    await passes(5000)
    await change('1')
    expect(names()).toContain('1')
    await change('p', 'Project')
    expect(names()).toEqual(['Project 2', 'Project 4'])
  })

  it('opening one again makes it the newest', async () => {
    await visit(record('first'))
    for (let i = 0; i < 19; i++) await visit(record(`${i}`))
    await visit(record('first'))
    await visit(record('new'))

    await change('first')
    expect(names()).toEqual(['first'])
    await change('0')
    expect(names()).toEqual([])
  })

  it('does not count what was loaded ahead, and what does not count as viewed', async () => {
    await client.prefetchQuery(record('a'))
    await visit(query(['User', 'item', 'a', 'get_history'], 'history', false))

    await change('a')

    expect(names()).toEqual([])
  })

  it('keeps the lists the user opened when many records each read their own settings', async () => {
    await visit(list('Project'))
    for (let i = 0; i < 6; i++) {
      const { queryKey, meta } = settingsOf('project', `${i}`)
      await visit(query(queryKey, `settings ${i}`, meta?.viewed))
    }

    await change('p', 'Project')

    expect(names()).toEqual(['Project'])
  })

  it('refetches at most once per 5 seconds, and once more after a burst', async () => {
    await visit(record('a'))
    await change('a')
    asked.mockClear()

    for (let i = 0; i < 4; i++) {
      await passes(1000)
      await freshness.hinted([{ type: 'User', id: 'a', version: ++version }])
    }
    expect(names()).toEqual([])
    await passes(20_000)

    expect(names()).toEqual(['a'])
  })

  it('waits while the page is hidden, and then catches up once', async () => {
    await visit(record('a'))
    visible = false
    for (let i = 0; i < 3; i++) {
      await change('a')
      await passes(10_000)
    }
    expect(names()).toEqual([])

    show()
    await passes(20_000)

    expect(names()).toEqual(['a'])
  })

  it('does not refetch what is on screen a second time', async () => {
    const leave = new QueryObserver(client, record('a')).subscribe(() => {})
    await passes(0)

    await change('a')
    await passes(20_000)
    leave()

    expect(names()).toEqual(['a'])
  })

  it('does not refetch what has left the cache', async () => {
    await visit(record('a'))
    visible = false
    await change('a')
    client.removeQueries({ queryKey: record('a').queryKey })

    show()
    await passes(0)

    expect(names()).toEqual([])
  })

  describe('add', () => {
    /** Queries with old data, as an earlier visit leaves them. */
    const fromBefore = (ids: string[]) =>
      ids.map((id) => {
        const old = client.getQueryCache().build(client, client.defaultQueryOptions(record(id)))
        old.setData('old')
        old.invalidate()
        return old as unknown as Query
      })

    it('refetches what it is given, the newest first, two at a time, while somebody can see it', async () => {
      visible = false
      recent.add(fromBefore(['newest', 'older', 'oldest']))
      await passes(0)
      expect(names()).toEqual([])

      show()
      expect(names()).toEqual(['newest', 'older'])
      await passes(0)

      expect(names()).toEqual(['newest', 'older', 'oldest'])
    })

    it('keeps what was opened meanwhile as the newest', async () => {
      for (const id of ['a', 'b', '0']) await visit(record(id))

      recent.add(fromBefore(Array.from({ length: 20 }, (_, i) => `${i}`)))
      await passes(5000)
      asked.mockClear()
      await freshness.reset(false)
      await passes(0)

      // Three from now, of which '0' was also in the earlier visit, and the 17 newest of the others.
      expect(new Set(names())).toEqual(new Set(['a', 'b', '0', ...Array.from({ length: 17 }, (_, i) => `${i + 1}`)]))
    })

    it('does nothing after stop', async () => {
      recent.stop()

      recent.add(fromBefore(['a']))
      await passes(5000)

      expect(names()).toEqual([])
    })

    it('drops those of the earlier visit first when more are opened', async () => {
      recent.add(fromBefore(Array.from({ length: 20 }, (_, i) => `${i}`)))
      await passes(0)
      await visit(record('new'))

      await change('19')
      expect(names()).toEqual([])
      await passes(5000)
      await change('18')
      expect(names()).toEqual(['18'])
    })
  })

  it('catches up two at a time after a reset', async () => {
    for (const id of ['a', 'b', 'c']) await visit(record(id))
    asked.mockClear()

    await freshness.reset(false)
    expect(names()).toEqual(['a', 'b'])
    await passes(0)

    expect(names()).toEqual(['a', 'b', 'c'])
  })
})
