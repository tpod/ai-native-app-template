import { useQuery } from '@tanstack/react-query'
import { scheduledRunsOf, scheduleStatus } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import { DialogButton } from '@/components/dialog-button'
import { Section } from '@/components/facts'
import { Loading, QueryError } from '@/components/load-state'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { RunProblem, RunState } from '@/components/run-state'
import { formatMoment } from '@/lib/app-time'
import { scheduledRunItems } from '@/lib/schedule-items'
import { actionText, type ScheduledRun } from '@/lib/schedule-labels'
import { useCan } from '@/lib/session-context'

type Props = {
  /** The type of the record as its history names it, such as `Repair`. */
  subjectType: string
  subjectId: string
  /** What the page calls the record. */
  name: string
}

function PauseButton({ subjectType, subjectId, name, paused }: Props & { paused: boolean }) {
  const words = paused
    ? ({ action: 'resume_schedule', label: 'Resume', done: 'Schedule resumed' } as const)
    : ({ action: 'pause_schedule', label: 'Pause', done: 'Schedule paused' } as const)
  const title = `${words.label} the schedule of ${name}`
  return (
    <DialogButton
      variant="ghost"
      size="sm"
      aria-label={title}
      dialog={(control) => (
        <PreviewConfirmDialog control={control} action={words.action} input={{ subjectType, subjectId }} title={title} done={words.done} />
      )}
    >
      {words.label}
    </DialogButton>
  )
}

function Run({ run }: { run: ScheduledRun }) {
  return (
    <li className="flex items-start justify-between gap-2">
      <div className="flex min-w-0 flex-col items-start gap-1 wrap-anywhere">
        <span className="font-medium">{actionText(run.action)}</span>
        <time dateTime={run.dueAt}>{formatMoment(run.dueAt)}</time>
        <span className="text-muted-foreground">{run.dueRule}</span>
        <span className="text-muted-foreground">{run.why}</span>
        <RunState run={run} />
        <RunProblem run={run} />
      </div>
      <ActionMenu label={`Actions for “${actionText(run.action)}”`} items={scheduledRunItems(run)} />
    </li>
  )
}

/**
 * What happens by itself to a record later, beside it on its own page, with the way to change or pause it. Renders
 * nothing for users who may not read schedules.
 */
export function PlannedRuns(props: Props) {
  const { subjectType, subjectId } = props
  const enabled = useCan()('schedule.read')
  const runs = useQuery({ ...scheduledRunsOf(subjectType, subjectId), enabled })
  const status = useQuery({ ...scheduleStatus(subjectType, subjectId), enabled })
  if (!enabled) return null
  const failed = runs.error ? runs : status.error ? status : undefined
  const pausedAt = status.data?.pausedAt

  return (
    <Section title="Planned" actions={status.data?.canManage && <PauseButton {...props} paused={!!pausedAt} />}>
      {failed?.error && <QueryError error={failed.error} onRetry={failed.refetch} />}
      {pausedAt && <p className="text-sm">Paused since {formatMoment(pausedAt)}. Nothing starts until it is resumed.</p>}
      {runs.isPending ? (
        <Loading />
      ) : runs.data && runs.data.items.length > 0 ? (
        <ul className="flex flex-col gap-4 text-sm">
          {runs.data.items.map((run) => (
            <Run key={run.id} run={run} />
          ))}
        </ul>
      ) : (
        !runs.error && <p className="text-sm text-muted-foreground">Nothing is planned.</p>
      )}
    </Section>
  )
}
