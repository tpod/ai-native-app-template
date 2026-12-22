import { useEffect, useEffectEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { fetchSession } from '@/api/session'
import { useCache } from '@/lib/cache-context'
import { startLiveUpdates } from '@/lib/live-updates'
import { visibleNav } from '@/lib/nav'
import { keepRecentFresh } from '@/lib/recent'
import { refreshSession } from '@/lib/refetch'
import { useCan, useSession } from '@/lib/session-context'

const page = {
  isVisible: () => document.visibilityState === 'visible',
  onVisible(listener: () => void) {
    const changed = () => page.isVisible() && listener()
    document.addEventListener('visibilitychange', changed)
    return () => document.removeEventListener('visibilitychange', changed)
  },
}

/** Not every browser has requestIdleCallback. */
const whenIdle = (run: () => void) => {
  if ('requestIdleCallback' in window) requestIdleCallback(run)
  else setTimeout(run, 200)
}

/** Keeps what the browser has read up to date with changes by other users and agents. Renders nothing. */
export function LiveUpdates() {
  const client = useQueryClient()
  const { freshness, prefetcher } = useCache()
  const userId = useSession().user.id
  const can = useCan()

  const loadMenu = useEffectEvent(() => {
    const lists = visibleNav(can).flatMap(({ items }) => items.flatMap(({ preload }) => preload?.() ?? []))
    prefetcher.later(page, lists)
  })

  useEffect(() => {
    const stop = startLiveUpdates({
      userId,
      // The page the user came for first, and then what the menu leads to.
      onStart: () => void freshness.started().then(() => whenIdle(loadMenu)),
      onHints: (hints) => void freshness.hinted(hints),
      onReset: (clear) => void freshness.reset(clear),
      onConnection: freshness.connected,
      onOtherUser: () => window.location.reload(),
      hasSession: async () => (await refreshSession(client, fetchSession)).user !== null,
    })
    return () => {
      stop()
      freshness.connected(false)
    }
  }, [client, freshness, userId])

  useEffect(() => keepRecentFresh(client, freshness, page), [client, freshness])

  return null
}
