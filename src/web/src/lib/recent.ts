import type { Query, QueryClient } from '@tanstack/react-query'
import { PREFETCH_AT_ONCE, RECENT_LISTS, RECENT_RECORDS, REFETCH_EVERY_MS } from '@/lib/cache-config'
import type { Freshness } from '@/lib/freshness'

export type Page = {
  isVisible(): boolean
  /** Calls back each time the page is shown again. Returns how to stop. */
  onVisible(listener: () => void): () => void
}

export type Recent = {
  /** Also keeps these up to date, and refetches them now. They come from an earlier visit, the newest first. */
  add(queries: Query[]): void
  stop(): void
}

/**
 * Keeps the records and lists that were opened last up to date after they are left, so going back to one shows the
 * newest at once. What is on screen is refetched by itself.
 */
export function keepRecentFresh(client: QueryClient, freshness: Freshness, page: Page): Recent {
  const cache = client.getQueryCache()
  // By query hash, the one opened longest ago first.
  const records = new Set<string>()
  const lists = new Set<string>()
  const refetchedAt = new Map<string, number>()
  const early = new Map<string, ReturnType<typeof setTimeout>>()
  /** What to refetch as soon as there is room and somebody can see it. */
  const waiting = new Set<string>()
  let running = 0
  let isStopped = false

  const kindOf = ({ queryKey }: Query) => (queryKey[1] === 'item' ? ([records, RECENT_RECORDS] as const) : ([lists, RECENT_LISTS] as const))

  function opened(query: Query) {
    if (!query.meta?.viewed) return
    const [recent, most] = kindOf(query)
    recent.delete(query.queryHash)
    recent.add(query.queryHash)
    const [oldest] = recent
    if (recent.size <= most) return
    recent.delete(oldest)
    waiting.delete(oldest)
    refetchedAt.delete(oldest)
    clearTimeout(early.get(oldest))
    early.delete(oldest)
  }

  /** Puts it behind everything that is there already. Returns whether there was room. */
  function openedBefore(query: Query) {
    const [recent, most] = kindOf(query)
    if (!query.meta?.viewed || recent.has(query.queryHash) || recent.size >= most) return false
    const newer = [...recent]
    recent.clear()
    for (const hash of [query.queryHash, ...newer]) recent.add(hash)
    return true
  }

  function changed({ queryHash: hash }: Query) {
    if (!(records.has(hash) || lists.has(hash)) || early.has(hash)) return
    const left = (refetchedAt.get(hash) ?? -Infinity) + REFETCH_EVERY_MS - Date.now()
    const add = () => {
      early.delete(hash)
      waiting.add(hash)
      next()
    }
    if (left > 0) early.set(hash, setTimeout(add, left))
    else add()
  }

  function next() {
    while (running < PREFETCH_AT_ONCE && page.isVisible()) {
      const [hash] = waiting
      if (hash === undefined) return
      waiting.delete(hash)
      const query = cache.get(hash)
      if (!query || query.isActive() || !query.state.isInvalidated) continue
      refetchedAt.set(hash, Date.now())
      running++
      void client.refetchQueries({ queryKey: query.queryKey, exact: true, type: 'inactive' }, { cancelRefetch: false }).finally(() => {
        running--
        next()
      })
    }
  }

  const stops = [
    cache.subscribe((event) => {
      if (event.type === 'observerAdded') opened(event.query)
    }),
    freshness.onStale(changed),
    page.onVisible(next),
  ]
  return {
    add: (queries) => {
      if (!isStopped) queries.filter(openedBefore).forEach(changed)
    },
    stop: () => {
      isStopped = true
      for (const stop of stops) stop()
      for (const timer of early.values()) clearTimeout(timer)
      waiting.clear()
    },
  }
}
