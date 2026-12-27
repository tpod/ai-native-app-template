import { useCallback, useSyncExternalStore } from 'react'

const DAY = 24 * 60 * 60_000

/** Whether this moment has passed. The page follows the clock by itself: time passing changes no record, so nothing else tells it. */
export function usePassed(iso: string) {
  const at = Date.parse(iso)
  const subscribe = useCallback(
    (changed: () => void) => {
      let timer: number | undefined
      const wait = () => {
        const left = at - Date.now()
        if (left <= 0) return changed()
        // A browser's timer cannot wait for weeks.
        timer = window.setTimeout(wait, Math.min(left, DAY))
      }
      if (at > Date.now()) wait()
      return () => window.clearTimeout(timer)
    },
    [at],
  )
  return useSyncExternalStore(subscribe, () => at <= Date.now())
}
