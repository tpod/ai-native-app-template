import { createContext, useContext } from 'react'
import type { SessionUser } from '@/api/session'

export type SignedIn = { provider: string | null; user: SessionUser }

/** Set by `<SessionGate>`, which renders the app only for a signed-in user. */
export const SessionContext = createContext<SignedIn | null>(null)

export function useSession(): SignedIn {
  const session = useContext(SessionContext)
  if (!session) throw new Error('useSession needs a <SessionGate> above it.')
  return session
}

/** `useCan()('projects.write')`: hides what the Api would refuse. The Api still checks every call. */
export function useCan() {
  const { user } = useSession()
  return (permission: string) => user.permissions.includes(permission)
}
