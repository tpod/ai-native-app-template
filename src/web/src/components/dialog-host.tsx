import { useCallback, useRef, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router'
import { DialogHostContext, type OpenDialog, type RenderDialog } from '@/lib/dialog-host-context'
import { useSession } from '@/lib/session-context'

type Shown = {
  key: number
  render: RenderDialog
  returnFocus: () => HTMLElement | null
  onHold?: (held: boolean) => void
  open: boolean
  /** It works without being on screen, and may still have something to ask or to say. */
  held: boolean
}

const heldOnly = (dialogs: Shown[]) => dialogs.filter(({ held }) => held)

/**
 * Holds the dialog that a menu or a `<DialogButton>` opened, above the page. A dialog inside a row would close as soon as a refetch
 * drops the row; here it stays on the record it was opened for. A closed dialog stays mounted until the next one
 * replaces it, so that its closing animation and focus return can run. Going to another page drops it: its record is
 * not on that page. A change of only the search, such as a filter, keeps it. A user who loses a permission loses the
 * dialog too, because it may show what they may no longer read.
 *
 * A dialog with `confirm="when-needed"` works unseen. Several can do so at once, and neither the next dialog nor
 * another page drops one before it is done.
 */
export function DialogHost({ children }: { children: ReactNode }) {
  const [dialogs, setDialogs] = useState<Shown[]>([])
  const { pathname } = useLocation()
  const [page, setPage] = useState(pathname)
  if (page !== pathname) {
    setPage(pathname)
    setDialogs(heldOnly)
  }
  const { permissions } = useSession().user
  const [allowed, setAllowed] = useState(permissions)
  if (allowed !== permissions) {
    setAllowed(permissions)
    if (allowed.some((permission) => !permissions.includes(permission))) setDialogs([])
  }
  // Never starts again, so that a dialog that finishes late can only close itself.
  const lastKey = useRef(0)
  const open = useCallback<OpenDialog>((render, returnFocus, onHold) => {
    const key = ++lastKey.current
    setDialogs((current) => [...heldOnly(current), { key, render, returnFocus, onHold, open: true, held: false }])
  }, [])

  const change = (key: number, to: Partial<Shown>) =>
    setDialogs((current) => current.map((dialog) => (dialog.key === key ? { ...dialog, ...to } : dialog)))

  return (
    <DialogHostContext value={open}>
      {children}
      {dialogs.map((dialog) => (
        <DialogSlot key={dialog.key} dialog={dialog} onChange={(to) => change(dialog.key, to)} />
      ))}
    </DialogHostContext>
  )
}

function DialogSlot({ dialog, onChange }: { dialog: Shown; onChange: (to: Partial<Shown>) => void }) {
  return dialog.render({
    open: dialog.open,
    onOpenChange: (open) => !open && onChange({ open: false }),
    returnFocus: dialog.returnFocus,
    hold: (held) => {
      if (held === dialog.held) return
      onChange({ held })
      dialog.onHold?.(held)
      // As if a dialog had opened and closed: from a menu item back to the menu's button.
      if (held) dialog.returnFocus()?.focus({ preventScroll: true })
    },
  })
}
