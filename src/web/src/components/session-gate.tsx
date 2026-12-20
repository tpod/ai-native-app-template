import { useEffect, useState, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { fetchSession, redirectToSignIn } from '@/api/session'
import { Button } from '@/components/ui/button'
import { SessionContext, type SignedIn } from '@/lib/session-context'

/**
 * Shows the app to a signed-in user and sends anyone else to sign in. The query is refetched after every action and
 * when the window gets focus, so a changed role shows without a reload.
 */
export function SessionGate({ children }: { children: ReactNode }) {
  const { data, error, isFetching, refetch } = useQuery({ queryKey: ['session'], queryFn: fetchSession, retry: false })

  if (!data) {
    // Never a redirect: while the Api is down, that would loop.
    return error ? (
      <Centered>
        <p className="text-destructive">{error.message}</p>
        <Button variant="outline" disabled={isFetching} onClick={() => void refetch()}>
          Try again
        </Button>
      </Centered>
    ) : (
      <Loading />
    )
  }
  if (data.user) return <SignedInApp session={{ provider: data.provider, user: data.user }}>{children}</SignedInApp>
  if (data.provider) return <ToSignIn />
  return (
    <Centered>
      <p>No sign-in provider is configured. Set Auth:Provider.</p>
    </Centered>
  )
}

/** Another tab can sign in as someone else. Then this one starts again, so nothing the first user saw stays in memory. */
function SignedInApp({ session, children }: { session: SignedIn; children: ReactNode }) {
  const [startedAs] = useState(session.user.id)
  return session.user.id === startedAs ? <SessionContext value={session}>{children}</SessionContext> : <StartAgain />
}

function StartAgain() {
  useEffect(() => window.location.reload(), [])
  return <Loading />
}

function ToSignIn() {
  useEffect(redirectToSignIn, [])
  return <Loading />
}

function Loading() {
  return (
    <Centered>
      <p className="text-muted-foreground">Loading…</p>
    </Centered>
  )
}

function Centered({ children }: { children: ReactNode }) {
  return <div className="mx-auto flex max-w-4xl flex-col items-start gap-4 p-6">{children}</div>
}
