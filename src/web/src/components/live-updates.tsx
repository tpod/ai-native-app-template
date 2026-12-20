import { useEffect } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { fetchSession } from '@/api/session'
import { startLiveUpdates } from '@/lib/live-updates'
import { refetchData, startOver } from '@/lib/refetch'
import { useSession } from '@/lib/session-context'

/** Keeps the open page up to date with changes by other users and agents. Renders nothing. */
export function LiveUpdates() {
  const client = useQueryClient()
  const userId = useSession().user.id

  useEffect(
    () =>
      startLiveUpdates({
        userId,
        onChange: () => void refetchData(client),
        onReset: (clear) => void startOver(client, { clear }),
        onOtherUser: () => window.location.reload(),
        hasSession: async () => {
          const session = await fetchSession()
          // <SessionGate> sees it too, and leads to the sign-in page when the session has ended.
          client.setQueryData(['session'], session)
          return session.user !== null
        },
      }),
    [client, userId],
  )

  return null
}
