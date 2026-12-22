import { useEffect, useRef, type FocusEvent, type RefObject } from 'react'
import { FOCUS_FALLBACK, recoverFocus } from '@/lib/focus'

/**
 * Keeps the keyboard in a list when the control that has focus goes away, as when a live update removes its row: focus
 * moves to the table, else to the list, else to the page. Spread the result on the element of `list`, which needs
 * `tabIndex={-1}`.
 */
export function useKeepFocus(list: RefObject<HTMLElement | null>) {
  const focused = useRef<Element | null>(null)

  // After every render, because any of them can remove the control.
  useEffect(() => {
    if (!focused.current || focused.current.isConnected) return
    focused.current = null
    recoverFocus(list.current?.querySelector<HTMLElement>(`[${FOCUS_FALLBACK}]`) ?? list.current)
  })

  useEffect(
    () => () => {
      if (!focused.current) return
      // Later, when the elements are gone. After a navigation, focus is on the new page and stays there.
      setTimeout(() => recoverFocus(null))
    },
    [],
  )

  return {
    onFocus: (event: FocusEvent) => {
      focused.current = event.target
    },
    // React does not report the blur of an element that it removes, so what is still remembered then has gone.
    onBlur: () => {
      focused.current = null
    },
  }
}
