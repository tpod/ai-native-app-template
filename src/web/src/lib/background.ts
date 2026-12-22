/** After this long without input, a request is one that nobody asked for. */
const ATTENDED_MS = 60_000

// Loading the page counts as input.
let lastInput = Date.now()

for (const type of ['pointerdown', 'keydown', 'click'] as const) {
  // Optional: tests run without a page.
  globalThis.addEventListener?.(type, () => (lastInput = Date.now()), { capture: true, passive: true })
}

/**
 * Whether nobody is at the page. Such requests carry `X-Background: 1` and do not extend the session, so a page that
 * keeps itself up to date still signs out. Judged by input and not per request, because a refetch, a retry and the
 * second page of a list cannot tell who started them.
 */
export function isBackground(): boolean {
  return Date.now() - lastInput > ATTENDED_MS
}

let lastUse = Date.now()

/** Call for each request that is sent. Returns whether it is a background one; any other extends the session. */
export function noteRequest(): boolean {
  const background = isBackground()
  if (!background) lastUse = Date.now()
  return background
}

/** How long ago a request last extended the session. */
export const sinceLastUse = () => Date.now() - lastUse
