import { isBackground } from '@/lib/background'
import { api, backgroundHeaders } from './client'
import type { components } from './schema'

export type Session = components['schemas']['SessionResponse']
export type SessionUser = components['schemas']['SessionUser']

/** Who is signed in, or a null user. Throws when the Api does not answer. */
export async function fetchSession(): Promise<Session> {
  const { data, response } = await api.GET('/api/auth/session', {
    headers: isBackground() ? backgroundHeaders : undefined,
  })
  if (!data) throw new Error(`The app could not read your session (status ${response.status}).`)
  return data
}

let leaving = false

function leaveTo(url: string) {
  leaving = true
  window.location.assign(url)
}

// The Back button can restore the page we left, frozen as it was. Start it again instead of showing an old session.
// Optional: tests run without a page.
globalThis.addEventListener?.('pageshow', (event) => {
  if ((event as PageTransitionEvent).persisted && leaving) window.location.reload()
})

/** Leaves for the sign-in page, which returns here. Several calls can fail at once, so only the first one navigates. */
export function redirectToSignIn() {
  if (leaving) return
  const here = window.location.pathname + window.location.search + window.location.hash
  leaveTo(`/api/auth/sign-in?returnUrl=${encodeURIComponent(here)}`)
}

/** Ends the session and starts the app again, so nothing the user saw stays in memory. Throws when the Api refuses. */
export async function signOut() {
  const { response } = await api.POST('/api/auth/sign-out')
  if (!response.ok) throw new Error(`Signing out failed (status ${response.status}).`)
  leaveTo('/')
}
