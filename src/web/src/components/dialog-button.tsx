import { useRef, useState, type ComponentProps } from 'react'
import { WorkingLabel } from '@/components/pending-button'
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
 * removes the button. Focus then returns to the list around it. While a dialog with `confirm="when-needed"` works
 * unseen, the button shows it and does nothing.
 */
export function DialogButton({ dialog, returnFocus, children, ...button }: Props) {
  const ref = useRef<HTMLButtonElement>(null)
  const [working, setWorking] = useState(false)
  const openDialog = useOpenDialog()
  return (
    <Button
      ref={ref}
      aria-haspopup="dialog"
      {...button}
      // Not disabled: it would lose focus.
      aria-busy={working || undefined}
      onClick={() => !working && openDialog(dialog, returnFocus ?? returnTarget(ref.current), setWorking)}
    >
      <WorkingLabel working={working}>{children}</WorkingLabel>
    </Button>
  )
}
