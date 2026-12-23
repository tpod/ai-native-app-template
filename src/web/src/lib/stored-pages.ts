import type { Query, QueryClient, QueryObserverOptions } from '@tanstack/react-query'
import { isRefused, problemOf } from '@/api/problem-error'
import { isStored, optionsFor } from '@/api/queries'
import { RECENT_LISTS, RECENT_RECORDS, SAVE_AFTER_MS } from '@/lib/cache-config'
import { createSealer } from '@/lib/cache-crypto'
import type { EntryDb } from '@/lib/entry-db'
import { createPageStore, tidy, type PageStore, type StoredPage } from '@/lib/page-store'

/** Just before this page was loaded. Data from the store is never marked newer than this. */
export const LOADED_AT = Date.now()

/** Whether data with this time was read by an earlier visit, so that nobody knows yet what changed since. */
export const isFromStore = (dataUpdatedAt: number) => 0 < dataUpdatedAt && dataUpdatedAt < LOADED_AT

export type StoredPages = {
  /** What the session says. The store is off until there is a key. */
  setKey(userId: string, cacheKey: string | null): Promise<void>
  /** Deletes what this user has stored, and goes on. */
  clear(): Promise<void>
  /** Loads what was viewed last into the cache, as stale data, and returns it, newest first. */
  warmUp(): Promise<Query[]>
  /** Deletes what is too old or too much, of every user. */
  tidyUp(): Promise<void>
  /** Saves at once what still waits. */
  flush(): Promise<void>
  stop(): void
}

type Open = {
  store: PageStore
  /** What was asked for before this time is not saved: the user may have lost access to it since. */
  since: number
}

/**
 * Keeps the pages the user opened on this computer, encrypted, and shows them on the next visit while the server's
 * answer loads. The queries never wait for it, and work the same without it.
 *
 * @param format Says which code shaped the data, see `createSealer`.
 */
export function connectStoredPages(client: QueryClient, openDb: () => Promise<EntryDb | null>, format: string): StoredPages {
  /** The store for the newest key. A new object means that nothing read or asked before still counts. */
  let current: Promise<Open | null> = Promise.resolve(null)
  let database: Promise<EntryDb | null> | undefined
  let firstUser: string | undefined
  let isOver = false
  /** One after the other, so that an entry is not saved after it was deleted. */
  let queue = Promise.resolve()
  /** When each query was opened during this visit, by query hash. */
  const openedAt = new Map<string, number>()
  /** When the running request of a query began, and the one that brought its data. An answer follows the access of when it was asked for. */
  const askedAt = new WeakMap<Query, { request?: number; data?: number }>()
  const waiting = new Map<string, { query: Query; timer: ReturnType<typeof setTimeout> }>()

  function enqueue(work: () => Promise<void>) {
    // The app works without the store, so a failure only means that something is not stored.
    queue = queue.then(work).catch(() => {})
  }

  async function idle() {
    await current
    await queue
  }

  function show(query: Query, viewedAt: number) {
    enqueue(async () => {
      const open = await current
      if (!open || query.state.data !== undefined) return
      const page = await open.store.read(query.queryHash)
      if (!page || open !== (await current) || query.state.data !== undefined) return
      fill(query, page)
      await open.store.touch(query.queryHash, viewedAt)
    })
  }

  function save(query: Query) {
    enqueue(async () => {
      const open = await current
      const { queryHash, queryKey, state } = query
      const { data, dataUpdatedAt: updatedAt } = state
      if (!open || data === undefined || (askedAt.get(query)?.data ?? updatedAt) < open.since || isFromStore(updatedAt)) return
      const viewedAt = query.isActive() ? Date.now() : (openedAt.get(queryHash) ?? 0)
      await open.store.save(queryHash, { queryKey, data, updatedAt }, viewedAt)
    })
  }

  function opened(query: Query) {
    const viewedAt = Date.now()
    openedAt.set(query.queryHash, viewedAt)
    if (query.state.data === undefined) show(query, viewedAt)
    else if (isFromStore(query.state.dataUpdatedAt)) enqueue(async () => (await current)?.store.touch(query.queryHash, viewedAt))
    else save(query)
  }

  function saveSoon(query: Query) {
    if (waiting.has(query.queryHash)) return
    const timer = setTimeout(() => {
      waiting.delete(query.queryHash)
      save(query)
    }, SAVE_AFTER_MS)
    waiting.set(query.queryHash, { query, timer })
  }

  function stopWaiting(hash: string) {
    clearTimeout(waiting.get(hash)?.timer)
    waiting.delete(hash)
  }

  function forget({ queryHash }: Query) {
    stopWaiting(queryHash)
    enqueue(async () => (await current)?.store.forget(queryHash))
  }

  const unsubscribe = client.getQueryCache().subscribe((event) => {
    const { query } = event
    if (!isStored(query.meta)) return
    if (event.type === 'observerAdded') opened(query)
    if (event.type !== 'updated') return
    const { action } = event
    if (action.type === 'fetch') {
      const before = askedAt.get(query)
      // One more page of an infinite query joins the older ones, so all of it is as old as those.
      const request = (action.meta?.fetchMore && before?.data) || Date.now()
      askedAt.set(query, { ...before, request })
    }
    if (action.type === 'success') {
      const request = askedAt.get(query)?.request
      askedAt.set(query, { request, data: action.manual ? query.state.dataUpdatedAt : request })
    }
    if (action.type === 'success' && openedAt.has(query.queryHash) && !isFromStore(query.state.dataUpdatedAt)) saveSoon(query)
    if (action.type === 'error' && isRefused(problemOf(action.error))) forget(query)
  })

  return {
    setKey: (userId, cacheKey) => {
      const now = Date.now()
      const isFirst = firstUser === undefined
      firstUser ??= userId
      // Someone else signed in, in another tab. What this page holds is not theirs, and it is about to start again.
      isOver ||= userId !== firstUser
      const change = async (open: Open | null): Promise<Open | null> => {
        if (isOver || !cacheKey) return null
        const sealer = await createSealer(cacheKey, format)
        if (open?.store.owner === sealer.owner) return open
        // The user may see something else now.
        if (open) enqueue(() => open.store.clear())
        const db = await (database ??= openDb())
        return db && { store: createPageStore(db, sealer), since: isFirst ? 0 : now }
      }
      current = current.then(change).catch(() => null)
      return idle()
    },
    clear: () => {
      const since = Date.now()
      const before = current
      current = before.then((open) => open && { ...open, since })
      enqueue(async () => (await before)?.store.clear())
      return idle()
    },
    warmUp: async () => {
      const found: Query[] = []
      enqueue(async () => {
        const open = await current
        if (!open) return
        const pages = await open.store.recent({ records: RECENT_RECORDS, lists: RECENT_LISTS })
        if (open !== (await current)) return
        for (const page of pages) {
          const options = optionsFor(page.queryKey)
          if (!options) continue
          const query = client.getQueryCache().build(client, client.defaultQueryOptions(options as QueryObserverOptions))
          if (query.state.data !== undefined || query.state.fetchStatus !== 'idle') continue
          fill(query, page)
          // Newer data is saved, but nobody has looked at it during this visit.
          if (!openedAt.has(query.queryHash)) openedAt.set(query.queryHash, 0)
          found.push(query)
        }
      })
      await idle()
      return found
    },
    tidyUp: () => {
      enqueue(async () => {
        const db = await (database ??= openDb())
        if (db) await tidy(db, Date.now())
      })
      return idle()
    },
    flush: () => {
      for (const [hash, { query }] of [...waiting]) {
        stopWaiting(hash)
        save(query)
      }
      return idle()
    },
    stop: () => {
      unsubscribe()
      for (const hash of [...waiting.keys()]) stopWaiting(hash)
    },
  }
}

/** Puts a stored page into a query that has no data, as data that is stale. */
function fill(query: Query, { data, updatedAt }: StoredPage) {
  const dataUpdatedAt = Math.min(updatedAt, LOADED_AT - 1)
  if (query.state.status === 'pending') {
    // Not setState alone: a cancelled request goes back to what setData leaves, and that must include the data.
    query.setData(data, { updatedAt: dataUpdatedAt, manual: true })
    query.setState({ isInvalidated: true })
  } else if (!isRefused(problemOf(query.state.error))) {
    query.setState({ data, dataUpdatedAt, isInvalidated: true })
  }
}
