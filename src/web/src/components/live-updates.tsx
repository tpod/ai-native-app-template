import { useEffect } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { fetchSession } from '@/api/session'
import { useCache } from '@/lib/cache-context'
import { startLiveUpdates } from '@/lib/live-updates'
import { refreshSession } from '@/lib/refetch'
import { useSession } from '@/lib/session-context'

/** Keeps the open page up to date with changes by other users and agents. Renders nothing. */
export function LiveUpdates() {
  const client = useQueryClient()
  const { freshness } = useCache()
  const userId = useSession().user.id

  useEffect(() => {
    const stop = startLiveUpdates({
      userId,
      onStart: () => void freshness.started(),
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

  return null
}
