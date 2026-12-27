import { CircleCheckIcon, OctagonPauseIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'

type Named = { id: string; name: string; status: 'active' | 'suspended' }

/** The menu entry that stops new jobs for a contractor, or allows them again. */
export function suspendItem({ id, name, status }: Named): MenuItem {
  return status === 'active'
    ? {
        label: 'Suspend',
        icon: OctagonPauseIcon,
        destructive: true,
        action: 'suspend_contractor',
        dialog: (control) => (
          <PreviewConfirmDialog
            control={control}
            action="suspend_contractor"
            input={{ contractorId: id }}
            title={`Suspend ${name}`}
            done="Contractor suspended"
            destructive
          />
        ),
      }
    : {
        label: 'Reinstate',
        icon: CircleCheckIcon,
        action: 'reinstate_contractor',
        dialog: (control) => (
          <PreviewConfirmDialog
            control={control}
            action="reinstate_contractor"
            input={{ contractorId: id }}
            title={`Reinstate ${name}`}
            done="Contractor reinstated"
          />
        ),
      }
}
