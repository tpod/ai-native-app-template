import { HistoryIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { HistorySheet, type HistoryProps } from '@/components/history-sheet'

/** The "Business history" entry of an `<ActionMenu>`, left out for users who may not read history. */
export function historyItem(props: HistoryProps, can: (permission: string) => boolean): MenuItem | false {
  return (
    can('history.read') && {
      label: 'Business history',
      icon: HistoryIcon,
      dialog: (control) => <HistorySheet {...props} control={control} />,
    }
  )
}
