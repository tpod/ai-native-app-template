import { useEffect, useMemo, useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { runQuery, type QueryInput, type Result } from '@/api/actions'
import { useListState } from '@/hooks/use-list-state'
import { useSettledState } from '@/hooks/use-settled-state'
import type { FilterChoice } from '@/lib/list-state'
import {
  lastPage,
  toLoadedPage,
  toPageInput,
  type LoadedPage,
  type PageAnswer,
  type PagedFilter,
  type PagedQueryName,
  type PagedRow,
  type PagedSorts,
} from '@/lib/paged-list'

type Options<N extends PagedQueryName> = {
  query: N
  /** The first part of the query's key, such as `users`. */
  queryKey: string
  /** Keep `filters` and `sorts` at module scope: they make up the list's settings. */
  filters: PagedFilter<N>[]
  sorts: PagedSorts<N>
}

/** What a list in the address asks for, and the server's answer to it. The previous answer stays while the next one loads. */
export function usePagedList<N extends PagedQueryName>({ query, queryKey, filters, sorts }: Options<N>) {
  const settings = useMemo(
    // PagedFilter is a FilterChoice whose names and values are known to the query. TypeScript cannot see that for any N.
    () => ({ filters: filters as unknown as FilterChoice[], sortable: Object.keys(sorts), paged: true }),
    [filters, sorts],
  )
  const { state, set, reset } = useListState(settings)
  const settled = useSettledState(state)
  const input = toPageInput(settled, settings.filters, sorts)

  const answer = useQuery({
    queryKey: [queryKey, input],
    queryFn: async (): Promise<Result<LoadedPage<PagedRow<N>>>> => {
      // The types of `filters` and `sorts` already hold the query's own names and values.
      const result = await runQuery(query, input as unknown as QueryInput<N>)
      return 'problem' in result ? result : { data: toLoadedPage(result.data as PageAnswer<PagedRow<N>>, input, settings.filters) }
    },
    placeholderData: keepPreviousData,
  })

  // Rows can go while the page is open, or a link can be old. A page that no longer exists leads to the last one, but
  // only on the word of a fresh answer to what the address asks now: an old one may come from when the list was shorter.
  const loaded = answer.data && 'data' in answer.data ? answer.data.data : undefined
  const last = loaded && lastPage(loaded.total)
  const fresh = answer.isSuccess && !answer.isPlaceholderData && answer.fetchStatus === 'idle' && settled === state
  useEffect(() => {
    if (fresh && last !== undefined && state.page > last) set({ page: last })
  }, [fresh, last, state.page, set])

  // Until the last page is there, the rows that were on screen stay instead of a table without any.
  const exists = loaded !== undefined && last !== undefined && loaded.page <= last
  const [shown, setShown] = useState<typeof answer.data>()
  if (exists && shown !== answer.data) setShown(answer.data)
  const missing = loaded !== undefined && !exists

  return {
    state,
    set,
    reset,
    answer: { data: missing ? shown : answer.data, error: answer.error, refetch: answer.refetch },
    /** The rows answer an earlier question than the address asks now. */
    stale: settled !== state || answer.isPlaceholderData || missing,
    /** A request is running, so the rows may be about to change. */
    fetching: answer.isFetching,
  }
}
