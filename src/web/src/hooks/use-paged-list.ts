import { useEffect, useMemo } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { runQuery, type QueryInput, type Result } from '@/api/actions'
import { useDebouncedValue } from '@/hooks/use-debounced-value'
import { useListState } from '@/hooks/use-list-state'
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
  const search = useDebouncedValue(state.search)
  const input = toPageInput({ ...state, search }, settings.filters, sorts)

  const answer = useQuery({
    queryKey: [queryKey, input],
    queryFn: async (): Promise<Result<LoadedPage<PagedRow<N>>>> => {
      // The types of `filters` and `sorts` already hold the query's own names and values.
      const result = await runQuery(query, input as unknown as QueryInput<N>)
      return 'problem' in result ? result : { data: toLoadedPage(result.data as PageAnswer<PagedRow<N>>, input, settings.filters) }
    },
    placeholderData: keepPreviousData,
  })

  // Rows can go while the page is open, or a link can be old. A page that no longer exists leads to the last one.
  const loaded = answer.data && 'data' in answer.data && !answer.isPlaceholderData ? answer.data.data : undefined
  const last = loaded && lastPage(loaded.total)
  useEffect(() => {
    if (last !== undefined && state.page > last) set({ page: last })
  }, [last, state.page, set])

  return { state, set, reset, answer }
}
