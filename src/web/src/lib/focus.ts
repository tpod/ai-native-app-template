/** The id of the layout's `<main>`, which can take focus when there is nothing better. */
export const MAIN_ID = 'main'

/** Marks an element that takes focus when the control inside it that had focus is gone. It needs `tabIndex={-1}`. */
export const FOCUS_FALLBACK = 'data-focus-fallback'

export function focusMain(options?: FocusOptions) {
  document.getElementById(MAIN_ID)?.focus(options)
}

/** The nearest element that can stand in for the focused control, to be read before that control may go away. */
export function focusFallback() {
  return document.activeElement?.closest<HTMLElement>(`[${FOCUS_FALLBACK}]`) ?? null
}

/**
 * Where focus goes when a dialog opened from `button` closes: the button while it is on the page, else the
 * `FOCUS_FALLBACK` element around it, else nothing, which means the page's main region. Read when the dialog opens.
 */
export function returnTarget(button: HTMLElement | null): () => HTMLElement | null {
  const fallback = button?.closest<HTMLElement>(`[${FOCUS_FALLBACK}]`) ?? null
  return () => (button?.isConnected ? button : fallback?.isConnected ? fallback : null)
}

/** An `onCloseAutoFocus` handler that sends focus where `returnFocus` says, instead of to a trigger. */
export function focusOnClose(returnFocus: () => HTMLElement | null) {
  return (event: Event) => {
    event.preventDefault()
    const target = returnFocus()
    if (target) target.focus({ preventScroll: true })
    else focusMain({ preventScroll: true })
  }
}

/** Puts focus on `fallback`, or on the page's main region, if a closing dialog left it nowhere. */
export function recoverFocus(fallback: HTMLElement | null) {
  if (document.activeElement !== null && document.activeElement !== document.body) return
  if (fallback?.isConnected) fallback.focus({ preventScroll: true })
  else focusMain({ preventScroll: true })
}
