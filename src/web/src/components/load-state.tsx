import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'

/** Shown while a query has no data yet. */
export function Loading() {
  return (
    <p role="status" className="text-muted-foreground">
      Loading…
    </p>
  )
}

type Props = { error: Error; onRetry: () => unknown }

/** A query that got no answer at all. An error the server did answer with is a ProblemAlert. */
export function LoadError({ error, onRetry }: Props) {
  return (
    <Alert variant="destructive">
      <AlertTitle>Could not reach the server</AlertTitle>
      <AlertDescription>
        <p>Check your connection, then try again. ({error.message})</p>
        <Button variant="outline" size="sm" className="mt-2" onClick={() => void onRetry()}>
          Try again
        </Button>
      </AlertDescription>
    </Alert>
  )
}
