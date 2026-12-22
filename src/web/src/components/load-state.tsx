import { WifiOffIcon } from 'lucide-react'
import { problemOf } from '@/api/problem-error'
import { EmptyState } from '@/components/empty-state'
import { ProblemAlert } from '@/components/problem-alert'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'

/** A small part of a page that is still loading, such as a side panel. A whole page uses `QueryView`. */
export function Loading() {
  return (
    <p role="status" className="flex items-center gap-2 text-muted-foreground">
      <Spinner role={undefined} aria-label={undefined} aria-hidden />
      Loading…
    </p>
  )
}

type Props = { error: Error; onRetry: () => unknown }

const retry = (onRetry: () => unknown) => (
  <Button type="button" variant="outline" size="sm" onClick={() => void onRetry()}>
    Try again
  </Button>
)

/** Why a query failed: the problem the server answered with, or that it did not answer. Goes above data still shown. */
export function QueryError({ error, onRetry }: Props) {
  const problem = problemOf(error)
  if (!problem) return <LoadError error={error} onRetry={onRetry} />
  // The Api refuses the same request again, but a failure of the server may be over.
  return <ProblemAlert problem={problem}>{problem.status >= 500 && <div className="mt-2">{retry(onRetry)}</div>}</ProblemAlert>
}

/** A refetch got no answer, above data that is still shown. An error the server did answer with is a ProblemAlert. */
export function LoadError({ error, onRetry }: Props) {
  return (
    <Alert variant="destructive">
      <AlertTitle>Could not reach the server</AlertTitle>
      <AlertDescription>
        <p>Check your connection, then try again. ({error.message})</p>
        <div className="mt-2">{retry(onRetry)}</div>
      </AlertDescription>
    </Alert>
  )
}

/** A query got no answer, and there is nothing to show instead. */
export function NoAnswer({ error, onRetry, level }: Props & { level?: 1 | 2 }) {
  return (
    <EmptyState
      icon={WifiOffIcon}
      title="Could not reach the server"
      description={`Check your connection, then try again. (${error.message})`}
      action={retry(onRetry)}
      level={level}
    />
  )
}
