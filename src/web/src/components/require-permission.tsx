import type { ReactNode } from 'react'
import { useCan } from '@/lib/session-context'

/** Wrap a page's route in this. The links to the page are hidden too, but an address can be typed or shared. */
export function RequirePermission({ permission, children }: { permission: string; children: ReactNode }) {
  return useCan()(permission) ? children : <p className="text-muted-foreground">You do not have access to this page.</p>
}
