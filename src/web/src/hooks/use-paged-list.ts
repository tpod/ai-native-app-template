import { useEffect, useMemo, useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { QueryInput } from '@/api/actions'
import type { PagedListDefinition } from '@/api/queries'
import { useListState } from '@/hooks/use-list-state'
import { useSettledState } from '@/hooks/use-settled-state'
import { useShownAt } from '@/hooks/use-shown-at'
import type { FilterChoice } from '@/lib/list-state'
import { lastPage, toPageInput, type PagedFilter, type PagedQueryName, type PagedSorts } from '@/lib/paged-list'
import { nextPage } from '@/lib/prefetch-plan'

type Options<N extends PagedQueryName> = {
  list: PagedListDefinition<N>
  /** Keep `filters` and `sorts` at module scope: they make up the list's settings. */
  filters: PagedFilter<N>[]
  sorts: PagedSorts<N>
  only?: Partial<QueryInput<N>>
  prefix?: string
}

/** What a list in the address asks for, and the server's answer to it. The previous answer stays while the next one loads. */
export function usePagedList<N extends PagedQueryName>({ list, filters, sorts, only, prefix }: Options<N>) {
  const settings = useMemo(
    // PagedFilter is a FilterChoice whose names and values are known to the query. TypeScript cannot see that for any N.
    () => ({ filters: filters as unknown as FilterChoice[], sortable: Object.keys(sorts), paged: true, prefix }),
    [filters, sorts, prefix],
  )
  const { state, set, reset } = useListState(settings)
  const settled = useSettledState(state)
  const input = { ...toPageInput(settled, settings.filters, sorts), ...only }

  const answer = useQuery({ ...list.page(input), placeholderData: keepPreviousData })

  // Rows can go while the page is open, or a link can be old. A page that no longer exists leads to the last one, but
  // only on the word of a fresh answer to what the address asks now: an old one may come from when the list was shorter.
  const loaded = answer.data
  const last = loaded && lastPage(loaded.total)
  const fresh = answer.isSuccess && !answer.isPlaceholderData && answer.fetchStatus === 'idle' && settled === state
  useEffect(() => {
    if (fresh && last !== undefined && state.page > last) set({ page: last })
  }, [fresh, last, state.page, set])

  // Until the last page is there, the rows that were on screen stay instead of a table without any.
  const exists = loaded !== undefined && last !== undefined && loaded.page <= last
  const loadedAt = useShownAt(answer)
  const [shown, setShown] = useState<{ data?: typeof answer.data; at: number }>({ at: 0 })
  if (exists && (shown.data !== answer.data || shown.at !== loadedAt)) setShown({ data: answer.data, at: loadedAt })
  const missing = loaded !== undefined && !exists
  const { data, at: updatedAt } = missing ? shown : { data: answer.data, at: loadedAt }
  const following = loaded && nextPage(input.page, loaded.total)

  return {
    state,
    set,
    reset,
    answer: { data, dataUpdatedAt: updatedAt, error: answer.error, refetch: answer.refetch },
    /** The rows answer an earlier question than the address asks now. */
    stale: settled !== state || answer.isPlaceholderData || missing,
    /** A request is running, so the rows may be about to change. */
    fetching: answer.isFetching,
    updatedAt,
    /** The query of the page after this one. */
    next: following ? list.page({ ...input, page: following }) : undefined,
  }
}
