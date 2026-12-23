import { useEffect, useEffectEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { fetchSession } from '@/api/session'
import { useCache } from '@/lib/cache-context'
import { startLiveUpdates } from '@/lib/live-updates'
import { visibleNav } from '@/lib/nav'
import { keepRecentFresh } from '@/lib/recent'
import { refreshSession } from '@/lib/refetch'
import { useCan, useSession } from '@/lib/session-context'

const onVisibility = (state: DocumentVisibilityState, listener: () => void) => {
  const changed = () => document.visibilityState === state && listener()
  document.addEventListener('visibilitychange', changed)
  return () => document.removeEventListener('visibilitychange', changed)
}

const page = {
  isVisible: () => document.visibilityState === 'visible',
  onVisible: (listener: () => void) => onVisibility('visible', listener),
  onHidden: (listener: () => void) => onVisibility('hidden', listener),
}

/** Not every browser has requestIdleCallback. */
const whenIdle = (run: () => void) => {
  if ('requestIdleCallback' in window) requestIdleCallback(run)
  else setTimeout(run, 200)
}

/** Keeps what the browser has read up to date with changes by other users and agents. Renders nothing. */
export function LiveUpdates() {
  const client = useQueryClient()
  const { freshness, prefetcher, storedPages } = useCache()
  const userId = useSession().user.id
  const can = useCan()

  const loadMenu = useEffectEvent(() => {
    const lists = visibleNav(can).flatMap(({ items }) => items.flatMap(({ preload }) => preload?.() ?? []))
    prefetcher.later(page, lists)
  })

  useEffect(() => {
    const recent = keepRecentFresh(client, freshness, page)
    const loadMore = () => {
      loadMenu()
      void storedPages.warmUp().then(recent.add)
    }
    const stop = startLiveUpdates({
      userId,
      // The page the user came for first, and then what the menu leads to and what was viewed last.
      onStart: () => void freshness.started().then(() => whenIdle(loadMore)),
      onHints: (hints) => void freshness.hinted(hints),
      onReset: (clear) => {
        if (clear) void storedPages.clear()
        void freshness.reset(clear)
      },
      onConnection: freshness.connected,
      onOtherUser: () => window.location.reload(),
      hasSession: async () => (await refreshSession(client, fetchSession)).user !== null,
    })
    return () => {
      stop()
      recent.stop()
      freshness.connected(false)
    }
  }, [client, freshness, storedPages, userId])

  // Not with what follows the stream: what is too old must go, also when there is no stream.
  useEffect(() => whenIdle(() => void storedPages.tidyUp()), [storedPages])

  // A hidden page can be closed at any moment, without another word.
  useEffect(() => page.onHidden(() => void storedPages.flush()), [storedPages])

  return null
}
