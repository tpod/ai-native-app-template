import type { ReactNode } from 'react'
import { QueryClientProvider } from '@tanstack/react-query'
import { onCacheKey } from '@/api/session'
import { CacheContext, type Cache } from '@/lib/cache-context'
import { openEntryDb } from '@/lib/entry-db'
import { createFreshness } from '@/lib/freshness'
import { createPrefetcher } from '@/lib/prefetch'
import { createQueryClient } from '@/lib/query-client'
import { connectStoredPages } from '@/lib/stored-pages'

// The client asks how fresh its data is only once there is a query, and by then `cache` is there.
const client = createQueryClient((query) => cache.freshness.staleTime(query))
const freshness = createFreshness(client)
const storedPages = connectStoredPages(client, openEntryDb, __CACHE_FORMAT__)
const cache: Cache = { freshness, prefetcher: createPrefetcher(client, freshness), storedPages }

onCacheKey((userId, cacheKey) => void storedPages.setKey(userId, cacheKey))

/** What the browser has read, for the whole app. */
export function CacheProvider({ children }: { children: ReactNode }) {
  return (
    <QueryClientProvider client={client}>
      <CacheContext value={cache}>{children}</CacheContext>
    </QueryClientProvider>
  )
}
