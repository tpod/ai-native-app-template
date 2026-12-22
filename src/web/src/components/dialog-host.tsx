import { useCallback, useRef, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router'
import { DialogHostContext, type OpenDialog, type RenderDialog } from '@/lib/dialog-host-context'
import { useSession } from '@/lib/session-context'

type Shown = { key: number; render: RenderDialog; returnFocus: () => HTMLElement | null; open: boolean }

/**
 * Holds the one dialog that a menu or a `<DialogButton>` opened, above the page. A dialog inside a row would close as soon as a refetch
 * drops the row; here it stays on the record it was opened for. A closed dialog stays mounted until the next one
 * replaces it, so that its closing animation and focus return can run. Going to another page drops it: its record is
 * not on that page. A change of only the search, such as a filter, keeps it. A user who loses a permission loses the
 * dialog too, because it may show what they may no longer read.
 */
export function DialogHost({ children }: { children: ReactNode }) {
  const [shown, setShown] = useState<Shown | null>(null)
  const { pathname } = useLocation()
  const [page, setPage] = useState(pathname)
  if (page !== pathname) {
    setPage(pathname)
    setShown(null)
  }
  const { permissions } = useSession().user
  const [allowed, setAllowed] = useState(permissions)
  if (allowed !== permissions) {
    setAllowed(permissions)
    if (allowed.some((permission) => !permissions.includes(permission))) setShown(null)
  }
  // Never starts again, so that a dialog that finishes late can only close itself.
  const lastKey = useRef(0)
  const open = useCallback<OpenDialog>(
    (render, returnFocus) => setShown({ key: ++lastKey.current, render, returnFocus, open: true }),
    [],
  )

  return (
    <DialogHostContext value={open}>
      {children}
      {shown && (
        <DialogSlot
          key={shown.key}
          shown={shown}
          onClose={() => setShown((current) => (current?.key === shown.key ? { ...current, open: false } : current))}
        />
      )}
    </DialogHostContext>
  )
}

function DialogSlot({ shown, onClose }: { shown: Shown; onClose: () => void }) {
  return shown.render({ open: shown.open, onOpenChange: (open) => !open && onClose(), returnFocus: shown.returnFocus })
}
