import { Link } from 'react-router'
import { StatusBadge } from '@/components/status-badge'
import { usePassed } from '@/hooks/use-passed'
import { formatMoment } from '@/lib/app-time'
import { stateLabel, stateTone, type ScheduledRun } from '@/lib/schedule-labels'
import { useCan } from '@/lib/session-context'

/** The state of a planned run. It becomes overdue by itself while the page is open. */
export function RunState({ run }: { run: ScheduledRun }) {
  const passed = usePassed(run.dueAt)
  return <StatusBadge tone={stateTone(run.state, passed)}>{stateLabel(run.state, passed)}</StatusBadge>
}

/** What stopped a run, or when it is tried again. Nothing for one that only waits for its date. */
export function RunProblem({ run }: { run: Pick<ScheduledRun, 'state' | 'lastError' | 'lastErrorCode' | 'nextAttemptAt'> }) {
  const can = useCan()
  if (run.state === 'needs_attention')
    return (
      <p className="text-sm wrap-anywhere">
        {run.lastError}
        {run.lastErrorCode === 'rule.blocked' && can('rules.read') && (
          <>
            {' '}
            <Link to="/rules" className="underline underline-offset-4">
              See the rules
            </Link>
          </>
        )}
      </p>
    )
  if (!run.nextAttemptAt) return null
  return <p className="text-sm text-muted-foreground">Next try: {formatMoment(run.nextAttemptAt)}</p>
}
