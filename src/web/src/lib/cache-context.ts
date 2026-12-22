import { createContext, useContext } from 'react'
import type { Freshness } from '@/lib/freshness'
import type { Prefetcher } from '@/lib/prefetch'
import type { StoredPages } from '@/lib/stored-pages'

/** What works on the query cache besides the queries themselves. One of each for the whole app. */
export type Cache = { freshness: Freshness; prefetcher: Prefetcher; storedPages: StoredPages }

export const CacheContext = createContext<Cache | null>(null)

export function useCache(): Cache {
  const cache = useContext(CacheContext)
  if (!cache) throw new Error('useCache needs a <CacheContext>.')
  return cache
}
