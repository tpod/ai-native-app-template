import { useCallback, useState } from 'react'
import { readHidden, writeHidden } from '@/lib/hidden-columns'

/** The columns someone hid in the list `id`, kept in this browser. `columns` are the ones that may be hidden. */
export function useHiddenColumns(id: string, columns: { id: string; label: string }[]): [string[], (hidden: string[]) => void] {
  const [hidden, setHidden] = useState(() => readHidden(id, columns.map((c) => c.id)))
  const change = useCallback(
    (next: string[]) => {
      setHidden(next)
      writeHidden(id, next)
    },
    [id],
  )
  return [hidden, change]
}
