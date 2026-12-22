import { createContext, useContext, type ReactNode } from 'react'
import type { DialogControl } from '@/hooks/use-action-preview'

/** Draws a dialog with the control the host gives it. */
export type RenderDialog = (control: DialogControl) => ReactNode

/** Opens a dialog that outlives the element that asked for it, such as a row that a refetch removes. */
export type OpenDialog = (
  render: RenderDialog,
  returnFocus: () => HTMLElement | null,
  /** Told when the dialog starts and stops working without being on screen. */
  onHold?: (held: boolean) => void,
) => void

export const DialogHostContext = createContext<OpenDialog | null>(null)

export function useOpenDialog(): OpenDialog {
  const open = useContext(DialogHostContext)
  if (!open) throw new Error('useOpenDialog needs a <DialogHost> above it.')
  return open
}
