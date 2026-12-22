import { useCallback, useMemo, useState } from 'react'
import { useLocation, useSearchParams } from 'react-router'
import { readListState, writeListState, type ListConfig, type ListState } from '@/lib/list-state'

const blank: ListState = { search: '', filters: {} }

/**
 * A list's search, filters and sort, kept in the address. Changes replace the history entry, so Back leaves the
 * list instead of undoing each keystroke, and they keep the entry's state, such as the way back to another list.
 * With `config.privateSearch` the search stays in memory instead. Pass a `config` that keeps its reference (module scope or useMemo).
 */
export function useListState<T>(config: ListConfig<T>) {
  const [params, setParams] = useSearchParams()
  const location = useLocation()
  const [typed, setTyped] = useState('')
  const state = useMemo(() => {
    const read = readListState(params, config)
    return config.privateSearch ? { ...read, search: typed } : read
  }, [params, config, typed])

  const write = useCallback(
    (next: ListState) => {
      setTyped(next.search)
      const shared = config.privateSearch ? { ...next, search: '' } : next
      setParams((current) => writeListState(current, shared, config), { replace: true, state: location.state })
    },
    [setParams, config, location.state],
  )
  const set = useCallback((change: Partial<ListState>) => write({ ...state, ...change }), [write, state])
  const reset = useCallback(() => write({ ...blank, sort: state.sort }), [write, state.sort])

  return { state, set, reset }
}
