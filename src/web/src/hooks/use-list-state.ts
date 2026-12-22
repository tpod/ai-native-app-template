import { useCallback, useMemo, useState } from 'react'
import { useLocation, useSearchParams } from 'react-router'
import { readListState, writeListState, type ListSettings, type ListState } from '@/lib/list-state'

/**
 * A list's search, filters, sort and page, kept in the address. Changes replace the history entry, so Back leaves the
 * list instead of undoing each keystroke, and they keep the entry's state, such as the way back to another list.
 * Every change except one of the page itself returns to the first page.
 * With `settings.privateSearch` the search stays in memory instead. Pass `settings` that keep their reference (module scope or useMemo).
 */
export function useListState(settings: ListSettings) {
  const [params, setParams] = useSearchParams()
  const location = useLocation()
  const [typed, setTyped] = useState('')
  const state = useMemo(() => {
    const read = readListState(params, settings)
    return settings.privateSearch ? { ...read, search: typed } : read
  }, [params, settings, typed])

  const write = useCallback(
    (next: ListState) => {
      setTyped(next.search)
      const shared = settings.privateSearch ? { ...next, search: '' } : next
      setParams((current) => writeListState(current, shared, settings), { replace: true, state: location.state })
    },
    [setParams, settings, location.state],
  )
  const set = useCallback((change: Partial<ListState>) => write({ ...state, page: 1, ...change }), [write, state])
  const reset = useCallback(() => write({ search: '', filters: {}, sort: state.sort, page: 1 }), [write, state.sort])

  return { state, set, reset }
}
