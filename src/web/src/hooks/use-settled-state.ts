import { useEffect, useState } from 'react'
import type { ListState } from '@/lib/list-state'

/**
 * A list's state once its search has stopped changing for `delayMs`, so typing sends one request instead of one per
 * key. The whole state waits with the search: a new page with the old search would ask for something nobody chose.
 * A change of anything else counts at once.
 */
export function useSettledState(state: ListState, delayMs = 300) {
  const [settled, setSettled] = useState(state)
  // While rendering, not in an effect: https://react.dev/reference/react/useState#storing-information-from-previous-renders
  if (settled !== state && settled.search === state.search) setSettled(state)
  useEffect(() => {
    if (settled.search === state.search) return
    const timer = setTimeout(() => setSettled(state), delayMs)
    return () => clearTimeout(timer)
  }, [settled, state, delayMs])
  return settled
}
