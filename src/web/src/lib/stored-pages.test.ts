import { QueryObserver, type QueryClient, type QueryKey } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Problem } from '@/api/actions'
import { ProblemError } from '@/api/problem-error'
import { userList, webhookList, type CacheMeta } from '@/api/queries'
import { SAVE_AFTER_MS, STORE_MS } from './cache-config'
import type { EntryDb } from './entry-db'
import { createMemoryEntryDb } from './memory-entry-db'
import { createQueryClient } from './query-client'
import { connectStoredPages, isFromStore, type StoredPages } from './stored-pages'

const keyOf = (byte: number) => btoa(String.fromCharCode(...new Uint8Array(32).fill(byte)))
const problem = (status: number) => new ProblemError({ status, code: 'test.failed', title: 'Failed', detail: 'It failed.' } as Problem)

type Visit = { client: QueryClient; pages: StoredPages }

let db: EntryDb
const ends: (() => void)[] = []

/** The app is loaded, on the same computer as before. */
async function visit({ user = 'alice', key = 1 as number | null, openDb = async (): Promise<EntryDb | null> => db } = {}): Promise<Visit> {
  const client = createQueryClient()
  const pages = connectStoredPages(client, openDb, 'v1')
  ends.push(() => {
    pages.stop()
    client.clear()
  })
  await pages.setKey(user, key === null ? null : keyOf(key))
  return { client, pages }
}

const query = (queryFn: () => unknown, meta: CacheMeta = { viewed: true }, queryKey: QueryKey = ['User', 'list', 'list_users', {}]) => ({
  queryKey,
  queryFn,
  meta,
  retry: false,
})

/** Opens a page with this query. */
function open({ client }: Visit, options: ReturnType<typeof query>) {
  const observer = new QueryObserver(client, options)
  const leave = observer.subscribe(() => {})
  ends.push(leave)
  return { result: () => observer.getCurrentResult(), leave }
}

/** An answer that the test gives when it wants to. */
function heldBack() {
  let answer!: (data: unknown) => void
  let refuse!: (error: Error) => void
  const promise = new Promise((resolve, reject) => {
    answer = resolve
    refuse = reject
  })
  return { ask: () => promise, answer, refuse }
}

/** Opens the page, waits for its answer and saves it. */
async function visitOnce(data: unknown, options: Parameters<typeof visit>[0] = {}, queryKey?: QueryKey) {
  // Two pages that were viewed in the same millisecond have no order.
  await new Promise((resolve) => setTimeout(resolve, 2))
  const before = await visit(options)
  const page = open(before, query(async () => data, { viewed: true }, queryKey))
  await vi.waitFor(() => expect(page.result().data).toEqual(data))
  await before.pages.flush()
  page.leave()
}

const saved = async () => (await db.infos()).length

beforeEach(() => {
  db = createMemoryEntryDb()
})

afterEach(() => {
  for (const end of ends.splice(0)) end()
  vi.useRealTimers()
})

describe('showing a stored page', () => {
  it('shows an opened page on the next visit, as stale, and asks the server', async () => {
    await visitOnce('old')
    const { ask, answer } = heldBack()

    const now = await visit()
    const page = open(now, query(ask))
    await vi.waitFor(() => expect(page.result().data).toBe('old'))

    expect(page.result()).toMatchObject({ status: 'success', fetchStatus: 'fetching', isStale: true })
    expect(isFromStore(page.result().dataUpdatedAt)).toBe(true)

    answer('new')
    await vi.waitFor(() => expect(page.result().data).toBe('new'))
    expect(page.result().isStale).toBe(true)
    expect(isFromStore(page.result().dataUpdatedAt)).toBe(false)
  })

  it('finds the page also when it opens before the key is ready', async () => {
    await visitOnce('old')
    const client = createQueryClient()
    const pages = connectStoredPages(client, async () => db, 'v1')
    ends.push(pages.stop)

    void pages.setKey('alice', keyOf(1))
    const page = open({ client, pages }, query(heldBack().ask))

    await vi.waitFor(() => expect(page.result().data).toBe('old'))
  })

  it('keeps the stored data when the request is cancelled', async () => {
    await visitOnce('old')
    const now = await visit()
    const page = open(now, query(heldBack().ask))
    await vi.waitFor(() => expect(page.result().data).toBe('old'))

    await now.client.cancelQueries()

    expect(page.result().data).toBe('old')
  })

  it.each([
    ['replace an answer', async () => 'new', { data: 'new' }],
    ['bring back what was refused', () => Promise.reject(problem(403)), { data: undefined, status: 'error' }],
  ])('does not %s that came first', async (_, ask, expected) => {
    await visitOnce('old')
    const slow = heldBack()
    const get = db.get
    const slowGet = vi.spyOn(db, 'get').mockImplementation(async (id) => {
      await slow.ask()
      return get(id)
    })

    const now = await visit()
    const page = open(now, query(ask))
    await vi.waitFor(() => expect(page.result().fetchStatus).toBe('idle'))
    await vi.waitFor(() => expect(slowGet).toHaveBeenCalled())
    slow.answer(undefined)
    await now.pages.flush()

    expect(page.result()).toMatchObject(expected)
  })

  it('fills in after a request that got no answer, and keeps the error', async () => {
    await visitOnce('old')
    const slow = heldBack()
    const get = db.get
    vi.spyOn(db, 'get').mockImplementation(async (id) => {
      await slow.ask()
      return get(id)
    })

    const now = await visit()
    const page = open(now, query(() => Promise.reject(new TypeError('Failed to fetch'))))
    await vi.waitFor(() => expect(page.result().status).toBe('error'))
    slow.answer(undefined)

    await vi.waitFor(() => expect(page.result()).toMatchObject({ data: 'old', status: 'error' }))
    expect(isFromStore(page.result().dataUpdatedAt)).toBe(true)
  })
})

describe('saving', () => {
  it('saves only what was opened', async () => {
    const now = await visit()
    const list = query(async () => 'data')

    await now.client.prefetchQuery(list)
    open(now, query(async () => 'data', {}, ['preview', 'x']))
    open(now, query(async () => 'data', { alsoShows: ['User'] }, ['User', 'item', 'a', 'get_history']))
    open(now, query(async () => 'data', { viewed: true, stored: false }, ['User', 'item', 'a', 'get_user']))
    await vi.waitFor(() => expect(now.client.isFetching()).toBe(0))
    await now.pages.flush()
    expect(await saved()).toBe(0)

    open(now, { ...list, queryFn: heldBack().ask })
    await now.pages.flush()
    expect(await saved()).toBe(1)
  })

  it('saves new data once per second, and at once on flush', async () => {
    const now = await visit()
    const put = vi.spyOn(db, 'put')
    // The encryption needs the real event loop, so only what the timer needs is replaced.
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    const page = open(now, query(async () => 'data'))
    const refetch = () => page.result().refetch()
    await refetch()
    for (let i = 0; i < 3; i++) await refetch()

    vi.advanceTimersByTime(SAVE_AFTER_MS - 1)
    await now.pages.setKey('alice', keyOf(1))
    expect(put).not.toHaveBeenCalled()
    vi.advanceTimersByTime(1)
    await now.pages.setKey('alice', keyOf(1))
    expect(put).toHaveBeenCalledTimes(1)

    await refetch()
    await now.pages.flush()
    expect(put).toHaveBeenCalledTimes(2)
  })

  it('counts a view of a stored page', async () => {
    await visitOnce('old')
    const [{ viewedAt }] = await db.infos()
    vi.useFakeTimers({ toFake: ['Date'], now: viewedAt + 5000 })

    const now = await visit()
    const page = open(now, query(heldBack().ask))
    await vi.waitFor(() => expect(page.result().data).toBe('old'))
    await now.pages.flush()

    expect((await db.infos())[0].viewedAt).toBe(viewedAt + 5000)
  })

  it('forgets a refused page, also when a save was waiting', async () => {
    await visitOnce('old')
    const now = await visit()
    const answers = vi.fn().mockResolvedValueOnce('new').mockRejectedValue(problem(404))
    const page = open(now, query(answers))
    await vi.waitFor(() => expect(page.result().data).toBe('new'))

    await page.result().refetch()
    await now.pages.flush()

    expect(page.result().data).toBeUndefined()
    expect(await saved()).toBe(0)
  })
})

describe('the key', () => {
  it('a new key for the same user deletes the old entries, and does not store what was read before it', async () => {
    const now = await visit()
    const page = open(now, query(async () => 'before'))
    await vi.waitFor(() => expect(page.result().data).toBe('before'))
    await now.pages.flush()
    expect(await saved()).toBe(1)
    await new Promise((resolve) => setTimeout(resolve, 5))

    await now.pages.setKey('alice', keyOf(2))
    expect(await saved()).toBe(0)
    open(now, query(heldBack().ask))
    await now.pages.flush()
    expect(await saved()).toBe(0)

    await page.result().refetch()
    await now.pages.flush()
    expect(await saved()).toBe(1)
  })

  it('an answer to a request from before a new key is not stored', async () => {
    const now = await visit()
    const { ask, answer } = heldBack()
    const answers = vi.fn(ask).mockImplementationOnce(ask).mockResolvedValue('after')
    const page = open(now, query(answers))
    await new Promise((resolve) => setTimeout(resolve, 5))
    await now.pages.setKey('alice', keyOf(2))
    await new Promise((resolve) => setTimeout(resolve, 5))

    answer('asked before')
    await vi.waitFor(() => expect(page.result().data).toBe('asked before'))
    await now.pages.flush()
    expect(await saved()).toBe(0)

    await page.result().refetch()
    await now.pages.flush()
    expect(await saved()).toBe(1)
  })

  it('the key of another user leaves the entries, and nothing is stored from then on', async () => {
    await visitOnce('old')
    const now = await visit()

    await now.pages.setKey('bob', keyOf(2))
    const page = open(now, query(async () => 'data', { viewed: true }, ['User', 'list', 'other', {}]))
    await vi.waitFor(() => expect(page.result().data).toBe('data'))
    await now.pages.flush()

    expect(await saved()).toBe(1)
    expect(open(await visit(), query(heldBack().ask)).result().data).toBeUndefined()
    const again = open(await visit(), query(heldBack().ask))
    await vi.waitFor(() => expect(again.result().data).toBe('old'))
  })

  it('no key leaves the entries, and nothing is stored from then on', async () => {
    await visitOnce('old')
    const now = await visit()

    await now.pages.setKey('alice', null)
    const page = open(now, query(async () => 'data', { viewed: true }, ['User', 'list', 'other', {}]))
    await vi.waitFor(() => expect(page.result().data).toBe('data'))
    await now.pages.flush()

    expect(await saved()).toBe(1)
  })

  it('the same key again changes nothing', async () => {
    await visitOnce('old')
    const now = await visit()
    const page = open(now, query(heldBack().ask))

    await now.pages.setKey('alice', keyOf(1))
    await now.pages.flush()

    expect(page.result().data).toBe('old')
    expect(await saved()).toBe(1)
  })

  it.each<[string, (pages: StoredPages) => Promise<void>]>([
    ['the key changed', (pages) => pages.setKey('alice', keyOf(2))],
    ['everything was cleared', (pages) => pages.clear()],
  ])('what comes from the store after %s is ignored', async (_, change) => {
    await visitOnce('old')
    const slow = heldBack()
    const get = db.get
    const slowGet = vi.spyOn(db, 'get').mockImplementation(async (id) => {
      const found = await get(id)
      await slow.ask()
      return found
    })
    const now = await visit()
    const page = open(now, query(heldBack().ask))
    await vi.waitFor(() => expect(slowGet).toHaveBeenCalled())

    const changed = change(now.pages)
    slow.answer(undefined)
    await changed

    expect(page.result().data).toBeUndefined()
    expect(await saved()).toBe(0)
  })
})

describe('warmUp', () => {
  const page = { page: 1, pageSize: 25, includeCounts: true } as const
  const list = userList.page(page)

  it('loads what was viewed last with its definition, as stale data', async () => {
    await visitOnce('users', {}, list.queryKey)
    await visitOnce('webhooks', {}, webhookList({}).queryKey)
    const { client, pages } = await visit()

    const queries = await pages.warmUp()

    expect(queries.map(({ queryKey }) => queryKey)).toEqual([webhookList({}).queryKey, list.queryKey])
    const [, users] = queries
    expect(users.state).toMatchObject({ data: 'users', isInvalidated: true })
    expect(isFromStore(users.state.dataUpdatedAt)).toBe(true)
    expect(users.meta).toEqual(list.meta)
    expect(users.options.queryFn).toBeTypeOf('function')
    expect(client.isFetching()).toBe(0)
  })

  it('skips what has no definition, has data or is loading', async () => {
    const loading = userList.page({ ...page, page: 2 })
    await visitOnce('no definition', {}, ['User', 'list', 'gone', {}])
    await visitOnce('old', {}, list.queryKey)
    await visitOnce('old', {}, loading.queryKey)
    const now = await visit()
    now.client.setQueryData(list.queryKey, 'new' as never)
    void now.client.prefetchQuery(query(heldBack().ask, {}, loading.queryKey))

    expect(await now.pages.warmUp()).toEqual([])

    expect(now.client.getQueryData(list.queryKey)).toBe('new')
    expect(now.client.getQueryData(loading.queryKey)).toBeUndefined()
  })

  it('does not count as a view', async () => {
    await visitOnce('users', {}, list.queryKey)
    const [{ viewedAt }] = await db.infos()
    vi.useFakeTimers({ toFake: ['Date'], now: viewedAt + 5000 })
    const now = await visit()

    const [users] = await now.pages.warmUp()
    expect((await db.infos())[0].viewedAt).toBe(viewedAt)

    // Newer data is stored, for the visit after this one.
    users.setData('newer')
    await now.pages.flush()
    expect((await db.infos())[0]).toMatchObject({ viewedAt, updatedAt: viewedAt + 5000 })
  })

})

describe('what nobody viewed for 7 days', () => {
  it('is not shown', async () => {
    await visitOnce('old')
    vi.useFakeTimers({ toFake: ['Date'], now: Date.now() + STORE_MS + 1000 })

    const now = await visit()
    const page = open(now, query(heldBack().ask))
    await now.pages.flush()

    expect(page.result().data).toBeUndefined()
    expect(await saved()).toBe(0)
  })

  it('is deleted by tidyUp, also when it is of others and without a key', async () => {
    await visitOnce('old')
    vi.useFakeTimers({ toFake: ['Date'], now: Date.now() + STORE_MS + 1000 })
    const now = await visit({ key: null })

    await now.pages.tidyUp()

    expect(await saved()).toBe(0)
  })
})

describe('without a store', () => {
  it.each<[string, () => Promise<EntryDb | null>]>([
    ['is none', async () => null],
    ['fails to open', () => Promise.reject(new Error('blocked'))],
  ])('works when the database %s', async (_, openDb) => {
    const now = await visit({ openDb })

    const page = open(now, query(async () => 'data'))
    await vi.waitFor(() => expect(page.result().data).toBe('data'))
    await now.pages.flush()
    await now.pages.clear()
  })

  it('does not open the database without a key', async () => {
    const openDb = vi.fn(async () => db)

    const now = await visit({ key: null, openDb })
    await now.pages.flush()

    expect(openDb).not.toHaveBeenCalled()
  })
})
