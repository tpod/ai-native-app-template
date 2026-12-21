import { useCallback, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router'
import { DialogHostContext, type OpenDialog, type RenderDialog } from '@/lib/dialog-host-context'

type Shown = { key: number; render: RenderDialog; returnFocus: () => HTMLElement | null; open: boolean }

/**
 * Holds the one dialog that a menu or a `<DialogButton>` opened, above the page. A dialog inside a row would close as soon as a refetch
 * drops the row; here it stays on the record it was opened for. A closed dialog stays mounted until the next one
 * replaces it, so that its closing animation and focus return can run. Going to another page drops it: its record is
 * not on that page. A change of only the search, such as a filter, keeps it.
 */
export function DialogHost({ children }: { children: ReactNode }) {
  const [shown, setShown] = useState<Shown | null>(null)
  const { pathname } = useLocation()
  const [page, setPage] = useState(pathname)
  if (page !== pathname) {
    setPage(pathname)
    setShown(null)
  }
  const open = useCallback<OpenDialog>(
    (render, returnFocus) => setShown((current) => ({ key: (current?.key ?? 0) + 1, render, returnFocus, open: true })),
    [],
  )

  return (
    <DialogHostContext value={open}>
      {children}
      {shown && (
        <DialogSlot key={shown.key} shown={shown} onClose={() => setShown((current) => current && { ...current, open: false })} />
      )}
    </DialogHostContext>
  )
}

function DialogSlot({ shown, onClose }: { shown: Shown; onClose: () => void }) {
  return shown.render({ open: shown.open, onOpenChange: (open) => !open && onClose(), returnFocus: shown.returnFocus })
}
