import type { ReactNode } from 'react'
import { LockIcon } from 'lucide-react'
import { EmptyState } from '@/components/empty-state'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

/** Wrap a page's route in this. The links to the page are hidden too, but an address can be typed or shared. */
export function RequirePermission({ permission, children }: { permission: string; children: ReactNode }) {
  return useCan()(permission) ? children : <NoAccess />
}

export function NoAccess() {
  usePageTitle('No access')
  return <EmptyState icon={LockIcon} title="No access" description="You do not have access to this page." level={1} />
}
