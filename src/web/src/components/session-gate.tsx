import { useEffect, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { fetchSession, redirectToSignIn } from '@/api/session'
import { Button } from '@/components/ui/button'
import { SessionContext } from '@/lib/session-context'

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
  if (data.user) return <SessionContext value={{ provider: data.provider, user: data.user }}>{children}</SessionContext>
  if (data.provider) return <ToSignIn />
  return (
    <Centered>
      <p>No sign-in provider is configured. Set Auth:Provider.</p>
    </Centered>
  )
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
