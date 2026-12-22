import { useEffect, useEffectEvent, useRef } from 'react'
import type { ActionInput, ActionName, PreviewName, Problem } from '@/api/actions'
import { ActionPreview, ActionPreviewFooter } from '@/components/action-preview'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { useActionPreview, type Confirm, type DialogControl } from '@/hooks/use-action-preview'
import { focusOnClose } from '@/lib/focus'

type Props<N extends ActionName & PreviewName> = {
  action: N
  input: ActionInput<N>
  /** What the action does, as a command: "Archive project". Titles the dialog and labels its confirm button. */
  title: string
  /** What the success message says: "Project archived". */
  done: string
  destructive?: boolean
  /** `when-needed` does it at once, and asks only when a rule is broken or something else needs attention. */
  confirm?: Confirm
  onExecuted?: (result: unknown) => void
  /** Called when the dialog closes on a problem. Return true after moving focus, or `control.returnFocus` decides. */
  onRefused?: (problem: Problem) => boolean
  /** From the `<ActionMenu>` item or the `<DialogButton>` that opens it. */
  control: DialogControl
}

/**
 * Every UI mutation goes through here: preview on open, show what will change, execute with the
 * preview token on confirm. `confirm="when-needed"` leaves the dialog out while nothing needs attention.
 */
export function PreviewConfirmDialog<N extends ActionName & PreviewName>({
  action,
  input,
  control,
  title,
  done,
  destructive = false,
  confirm,
  onExecuted,
  onRefused,
}: Props<N>) {
  const review = useActionPreview({
    action,
    input,
    enabled: control.open,
    title,
    done,
    destructive,
    confirm,
    onExecuted,
    onDone: () => control.onOpenChange(false),
  })

  const hold = useEffectEvent((held: boolean) => control.hold?.(held))
  // Also let go when the host drops the dialog, or the button that opened it would stay busy.
  useEffect(() => {
    if (!review.working) return
    hold(true)
    return () => hold(false)
  }, [review.working])

  const heading = useRef<HTMLHeadingElement>(null)

  const handleOpenChange = (next: boolean) => {
    // Closing mid-execute would let the late success close a later dialog.
    if (!next && review.pending) return
    control.onOpenChange(next)
  }

  const handleCloseAutoFocus = (event: Event) => {
    if (review.problem && onRefused?.(review.problem)) {
      event.preventDefault()
      return
    }
    focusOnClose(control.returnFocus)(event)
  }

  return (
    <Dialog open={control.open && review.asks} onOpenChange={handleOpenChange}>
      {/* grid-cols-1 lets the column shrink, so a long unbroken value wraps instead of pushing the buttons off screen. */}
      <DialogContent
        className="max-h-[calc(100%-2rem)] grid-cols-1 overflow-y-auto wrap-anywhere sm:max-w-xl"
        // On the title, as in a `<FormDialog>`: a second Enter from what opened the dialog then neither cancels nor confirms.
        onOpenAutoFocus={(event) => {
          event.preventDefault()
          heading.current?.focus()
        }}
        onCloseAutoFocus={handleCloseAutoFocus}
      >
        <DialogHeader>
          <DialogTitle ref={heading} tabIndex={-1} className="outline-none">
            {title}
          </DialogTitle>
          <DialogDescription>{review.summary}</DialogDescription>
        </DialogHeader>
        <ActionPreview review={review} />
        <DialogFooter>
          <ActionPreviewFooter
            review={review}
            secondary={
              <Button variant="outline" disabled={review.pending} onClick={() => handleOpenChange(false)}>
                {review.noop ? 'Close' : 'Cancel'}
              </Button>
            }
          />
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
