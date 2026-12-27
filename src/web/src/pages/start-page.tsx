import { Navigate } from 'react-router'
import { NoAccess } from '@/components/require-permission'
import { visibleNav } from '@/lib/nav'
import { useCan } from '@/lib/session-context'

/** `/`: the first page of the user's own menu. */
export default function StartPage() {
  const first = visibleNav(useCan())[0]?.items[0]
  return first ? <Navigate to={first.to} replace /> : <NoAccess />
}
