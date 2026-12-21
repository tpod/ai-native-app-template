import { useRef, type ComponentProps } from 'react'
import { Button } from '@/components/ui/button'
import { useOpenDialog, type RenderDialog } from '@/lib/dialog-host-context'
import { returnTarget } from '@/lib/focus'

type Props = Omit<ComponentProps<typeof Button>, 'onClick' | 'asChild'> & {
  dialog: RenderDialog
  /** Where focus goes when the dialog closes, instead of this button. */
  returnFocus?: () => HTMLElement | null
}

/**
 * A button that opens a dialog above the page, as an `<ActionMenu>` item does, so the dialog stays when a refetch
 * removes the button. Focus then returns to the list around it.
 */
export function DialogButton({ dialog, returnFocus, ...button }: Props) {
  const ref = useRef<HTMLButtonElement>(null)
  const openDialog = useOpenDialog()
  return (
    <Button
      ref={ref}
      aria-haspopup="dialog"
      {...button}
      onClick={() => openDialog(dialog, returnFocus ?? returnTarget(ref.current))}
    />
  )
}
