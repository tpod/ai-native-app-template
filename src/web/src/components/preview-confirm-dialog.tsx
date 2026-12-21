import { useRef, useState, type ReactNode } from 'react'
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
  DialogTrigger,
} from '@/components/ui/dialog'
import { useActionPreview, type DialogControl } from '@/hooks/use-action-preview'
import { focusFallback, focusOnClose, recoverFocus } from '@/lib/focus'

type Props<N extends ActionName & PreviewName> = {
  action: N
  input: ActionInput<N>
  /** What the action does, as a command: "Archive project". Titles the dialog and labels its confirm button. */
  title: string
  /** What the success message says: "Project archived". */
  done: string
  destructive?: boolean
  onExecuted?: (result: unknown) => void
  /** Called when the dialog closes on a problem. Return true after moving focus, or the trigger gets it. */
  onRefused?: (problem: Problem) => boolean
} & (
  | {
      /** Rendered inside a DialogTrigger; the dialog owns its open state, so callers just pass a button. */
      trigger: ReactNode
      /** Where focus goes on close, instead of the trigger. */
      returnFocus?: () => HTMLElement | null
      control?: never
    }
  | {
      /** Opened by someone else, such as an `<ActionMenu>` item. */
      control: DialogControl
      trigger?: never
      returnFocus?: never
    }
)

/**
 * Every UI mutation goes through here: preview on open, show what will change, execute with the
 * preview token on confirm. Either with its own `trigger`, or opened through `control`.
 */
export function PreviewConfirmDialog<N extends ActionName & PreviewName>({
  action,
  input,
  trigger,
  returnFocus,
  control,
  title,
  done,
  destructive = false,
  onExecuted,
  onRefused,
}: Props<N>) {
  const [ownOpen, setOwnOpen] = useState(false)
  const open = control ? control.open : ownOpen
  const setOpen = control ? control.onOpenChange : setOwnOpen
  // Where focus goes if the action removes the trigger, as completing a task does.
  const fallback = useRef<HTMLElement | null>(null)
  const review = useActionPreview({
    action,
    input,
    enabled: open,
    title,
    done,
    destructive,
    onExecuted,
    onDone: () => setOpen(false),
  })

  const handleOpenChange = (next: boolean) => {
    // Closing mid-execute would let the late success close a later dialog.
    if (!next && review.pending) return
    if (next) fallback.current = focusFallback()
    setOpen(next)
  }

  const handleCloseAutoFocus = (event: Event) => {
    if (review.problem && onRefused?.(review.problem)) {
      event.preventDefault()
      return
    }
    const target = control?.returnFocus ?? returnFocus
    if (target) return focusOnClose(target)(event)
    // After the dialog has tried its trigger, which may be gone.
    queueMicrotask(() => recoverFocus(fallback.current))
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      {trigger && <DialogTrigger asChild>{trigger}</DialogTrigger>}
      {/* grid-cols-1 lets the column shrink, so a long unbroken value wraps instead of pushing the buttons off screen. */}
      <DialogContent
        className="max-h-[calc(100%-2rem)] grid-cols-1 overflow-y-auto wrap-anywhere sm:max-w-xl"
        onCloseAutoFocus={handleCloseAutoFocus}
      >
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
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
