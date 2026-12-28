import type { UseQueryResult } from '@tanstack/react-query'
import { Link } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { DialogButton } from '@/components/dialog-button'
import { Section } from '@/components/facts'
import { HistoryButton } from '@/components/history-button'
import { QueryError } from '@/components/load-state'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { StatusBadge } from '@/components/status-badge'
import { formatMoment } from '@/lib/app-time'
import { useCan } from '@/lib/session-context'

type Group = QueryResult<'list_schedule_groups'>[number]

/** A limit with the way to the setting that holds it. */
function Limit({ limit: { value, setting }, period }: { limit: Group['perHour']; period: string }) {
  const text = `${value} ${period}`
  if (!useCan()('settings.read')) return text
  return (
    <Link to={`/settings?search=${encodeURIComponent(setting)}`} className="underline underline-offset-4">
      {text}
    </Link>
  )
}

function StopButton({ group: { name, label, stopped } }: { group: Group }) {
  const title = `${stopped ? 'Release' : 'Stop'} ${label}`
  return (
    <DialogButton
      variant={stopped ? 'outline' : 'destructive'}
      size="sm"
      aria-label={title}
      dialog={(control) =>
        stopped ? (
          <PreviewConfirmDialog control={control} action="release_schedule_group" input={{ group: name }} title={title} done="Group released" />
        ) : (
          <PreviewConfirmDialog control={control} action="stop_schedule_group" input={{ group: name }} title={title} done="Group stopped" destructive />
        )
      }
    >
      {stopped ? 'Release' : 'Stop'}
    </DialogButton>
  )
}

function GroupLine({ group }: { group: Group }) {
  const can = useCan()
  return (
    <li className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
      <div className="flex min-w-0 flex-col gap-1 wrap-anywhere">
        <div className="flex flex-wrap items-center gap-2">
          <span className="font-medium">{group.label}</span>
          {group.stoppedAt && <StatusBadge tone="warning">Stopped since {formatMoment(group.stoppedAt)}</StatusBadge>}
          {Number(group.overdue) > 0 && <StatusBadge tone="warning">{group.overdue} overdue</StatusBadge>}
          {Number(group.needsAttention) > 0 && (
            <StatusBadge tone="warning">
              {group.needsAttention} {Number(group.needsAttention) === 1 ? 'needs' : 'need'} attention
            </StatusBadge>
          )}
        </div>
        <p className="text-muted-foreground">
          {group.startedLastHour} started in the last hour, at most <Limit limit={group.perHour} period="an hour" />
          {group.perDay && (
            <>
              {' '}
              and <Limit limit={group.perDay} period="a day" />
            </>
          )}
        </p>
      </div>
      <div className="flex items-center gap-1">
        {group.stateId && <HistoryButton aggregateType="ScheduleGroupState" aggregateId={group.stateId} label={group.label} />}
        {can('schedule.control') && <StopButton group={group} />}
      </div>
    </li>
  )
}

/** The groups that planned actions belong to: how fast each may start, what waits, and the emergency stop. */
export function ScheduleGroups({ groups }: { groups: Pick<UseQueryResult<Group[]>, 'data' | 'error' | 'refetch'> }) {
  if (!groups.error && !groups.data?.length) return null
  return (
    <Section title="Groups">
      {groups.error && <QueryError error={groups.error} onRetry={groups.refetch} />}
      {groups.data && (
        <ul className="flex flex-col gap-4 text-sm">
          {groups.data.map((group) => (
            <GroupLine key={group.name} group={group} />
          ))}
        </ul>
      )}
    </Section>
  )
}
