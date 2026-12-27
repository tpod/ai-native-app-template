import { setAppZone } from '@/lib/app-time'
import { noteRequest } from '@/lib/background'
import { api, backgroundHeaders } from './client'
import type { components } from './schema'

/**
 * Without the cache key: only what listens to `onCacheKey` gets that, so that it does not stay in memory. The time zone
 * is in `lib/app-time.ts`, for everything that shows a moment.
 */
export type Session = Omit<components['schemas']['SessionResponse'], 'cacheKey' | 'timeZone'>
export type SessionUser = components['schemas']['SessionUser']

type CacheKeyListener = (userId: string, cacheKey: string | null) => void

let cacheKeyListener: CacheKeyListener | undefined

/** Sets who is told the key for the browser's store, each time the session is read and somebody is signed in. */
export function onCacheKey(listener: CacheKeyListener) {
  cacheKeyListener = listener
}

/** Who is signed in, or a null user. Throws when the Api does not answer. */
export async function fetchSession(): Promise<Session> {
  const { data, response } = await api.GET('/api/auth/session', {
    headers: noteRequest() ? backgroundHeaders : undefined,
  })
  if (!data) throw new Error(`The app could not read your session (status ${response.status}).`)
  const { cacheKey, timeZone, ...session } = data
  setAppZone(timeZone)
  userOfPage ??= session.user?.id
  if (session.user) cacheKeyListener?.(session.user.id, cacheKey)
  return session
}

/** Whom everything on this page belongs to. Someone else needs a page of their own. */
let userOfPage: string | undefined

/** Whether someone else signed in in another tab: the tabs share one cookie, so this page's requests go out as theirs. */
export function isForOtherUser(response: Response) {
  const userId = response.headers.get('X-User-Id')
  return userId !== null && userOfPage !== undefined && userId !== userOfPage
}

/** Loads the app again, for whoever is signed in now. */
export function restart() {
  if (leaving) return
  leaving = true
  window.location.reload()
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
