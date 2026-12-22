import { useEffect, useState, type ReactNode } from 'react'
import type { UseQueryResult } from '@tanstack/react-query'
import { cn } from 'cn'
import { FileQuestionIcon, LockIcon } from 'lucide-react'
import { problemOf } from '@/api/problem-error'
import { EmptyState } from '@/components/empty-state'
import { NoAnswer, QueryError } from '@/components/load-state'
import { ProblemAlert } from '@/components/problem-alert'

/** Nothing shows while an answer comes quickly; a skeleton that flashes up is worse than a short wait. */
const SKELETON_DELAY_MS = 300

/** The title of `<NoAnswer>`. */
const NO_ANSWER = 'Could not reach the server'

type Props<T> = {
  query: Pick<UseQueryResult<T>, 'data' | 'error' | 'refetch'>
  /** Shown once the answer takes a while. */
  skeleton: ReactNode
  /** 1 when the page has no heading of its own while there is no data. */
  level?: 1 | 2
  children: (data: T) => ReactNode
}

/**
 * Chooses between loading, no answer, a problem and the content of one query. An error while data is shown, as when
 * a refetch fails, goes above the data and never replaces it: that could throw away a form someone is typing in.
 */
export function QueryView<T>(props: Props<T>) {
  return (
    <>
      {/* Stays mounted from loading to result: a screen reader only announces a change inside a region it knows. */}
      <span role="status" className="sr-only">
        {announcement(props.query)}
      </span>
      <Content {...props} />
    </>
  )
}

/** What the page shows without data. A `ProblemAlert` and a `LoadError` announce themselves. */
function announcement({ data, error }: Props<unknown>['query']) {
  if (data !== undefined) return ''
  if (!error) return 'Loading'
  const problem = problemOf(error)
  if (!problem) return NO_ANSWER
  if (problem.status === 404) return 'Not found'
  if (problem.status === 403) return 'No access'
  return ''
}

function Content<T>({ query: { data, error, refetch }, skeleton, level = 2, children }: Props<T>) {
  const late = useLate(data === undefined && !error)
  if (data === undefined) {
    if (!error) return late && skeleton
    const problem = problemOf(error)
    if (!problem) return <NoAnswer error={error} onRetry={refetch} level={level} />
    if (problem.status === 404) {
      return <EmptyState icon={FileQuestionIcon} title="Not found" description={problem.detail} level={level} />
    }
    if (problem.status === 403) {
      return <EmptyState icon={LockIcon} title="No access" description={problem.detail} level={level} />
    }
    return <ProblemAlert problem={problem} />
  }
  return (
    // Always here, also without the fade: an element that comes and goes would mount the content again.
    <div
      data-slot="query-content"
      className={cn('flex flex-col gap-3', late && 'animate-in duration-200 ease-out fade-in')}
    >
      {error && <QueryError error={error} onRetry={refetch} />}
      {children(data)}
    </div>
  )
}

/** Whether the last wait was long enough for a skeleton. Stays true once the content is there, until the next wait. */
function useLate(waiting: boolean) {
  const [late, setLate] = useState(false)
  const [waited, setWaited] = useState(waiting)
  if (waiting !== waited) {
    setWaited(waiting)
    if (waiting) setLate(false)
  }
  useEffect(() => {
    if (!waiting) return
    const timer = setTimeout(() => setLate(true), SKELETON_DELAY_MS)
    return () => clearTimeout(timer)
  }, [waiting])
  return late
}
