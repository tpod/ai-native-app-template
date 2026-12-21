import { useCallback, useMemo } from 'react'
import { useLocation, useSearchParams } from 'react-router'
import { readListState, writeListState, type ListConfig, type ListState } from '@/lib/list-state'

const blank: ListState = { search: '', filters: {} }

/**
 * A list's search, filters and sort, kept in the address. Changes replace the history entry, so Back leaves the
 * list instead of undoing each keystroke, and they keep the entry's state, such as the way back to another list.
 * Pass a `config` that keeps its reference (module scope or useMemo).
 */
export function useListState<T>(config: ListConfig<T>) {
  const [params, setParams] = useSearchParams()
  const location = useLocation()
  const state = useMemo(() => readListState(params, config), [params, config])

  const write = useCallback(
    (next: ListState) => setParams((current) => writeListState(current, next, config), { replace: true, state: location.state }),
    [setParams, config, location.state],
  )
  const set = useCallback((change: Partial<ListState>) => write({ ...state, ...change }), [write, state])
  const reset = useCallback(() => write({ ...blank, sort: state.sort }), [write, state.sort])

  return { state, set, reset }
}
