import type { ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { recoverFocus } from '@/lib/focus'

type Props<T> = {
  /** What to show, or null when there is nothing. Held only in the caller's state, never in a query cache. */
  value: T | null
  title: string
  description: string
  onClose: () => void
  children: (value: T) => ReactNode
}

/** Shows what the server never returns again, such as a secret. Only its own button closes it. */
export function ShownOnceDialog<T>({ value, title, description, onClose, children }: Props<T>) {
  return (
    <Dialog open={value !== null}>
      <DialogContent
        className="max-h-[calc(100%-2rem)] grid-cols-1 overflow-y-auto sm:max-w-lg"
        showCloseButton={false}
        onEscapeKeyDown={(e) => e.preventDefault()}
        onInteractOutside={(e) => e.preventDefault()}
        // It has no trigger to return focus to.
        onCloseAutoFocus={() => queueMicrotask(() => recoverFocus(null))}
      >
        {value !== null && (
          <>
            <DialogHeader>
              <DialogTitle>{title}</DialogTitle>
              <DialogDescription>{description}</DialogDescription>
            </DialogHeader>
            {children(value)}
            <DialogFooter>
              <Button onClick={onClose}>I have stored it</Button>
            </DialogFooter>
          </>
        )}
      </DialogContent>
    </Dialog>
  )
}
