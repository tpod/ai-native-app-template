import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { CalendarClockIcon } from 'lucide-react'
import { Link } from 'react-router'
import { scheduledRuns, scheduleGroups } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { RunProblem, RunState } from '@/components/run-state'
import { ScheduleGroups } from '@/components/schedule-groups'
import { ListSkeleton } from '@/components/skeletons'
import { usePageTitle } from '@/hooks/use-page-title'
import { formatMoment } from '@/lib/app-time'
import { historyItem } from '@/lib/history-item'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { recordLabel, recordTypes } from '@/lib/records'
import { scheduledRunItems, subjectText } from '@/lib/schedule-items'
import { actionText, runStates, type RunState as State, type ScheduledRun } from '@/lib/schedule-labels'
import { useCan } from '@/lib/session-context'

/** The record that a run is about, with the way to it when its type has a page. */
function Subject({ run }: { run: ScheduledRun }) {
  const path = recordTypes[run.subjectType]?.path?.(run.subjectId)
  const name = run.subjectName ?? 'without a name'
  return (
    <span className="wrap-anywhere">
      {recordLabel(run.subjectType)}{' '}
      {path ? (
        <Link to={path} className="font-medium underline underline-offset-4">
          {name}
        </Link>
      ) : (
        <span className="font-medium">{name}</span>
      )}
    </span>
  )
}

function RowActions({ run }: { run: ScheduledRun }) {
  const can = useCan()
  const { subjectType: aggregateType, subjectId: aggregateId } = run
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for “${actionText(run.action)}” of ${subjectText(run)}`}
        items={[...scheduledRunItems(run), historyItem({ aggregateType, aggregateId, label: subjectText(run) }, can)]}
      />
    </div>
  )
}

const columns: DataTableColumn<ScheduledRun>[] = [
  {
    id: 'subject',
    header: 'About',
    cell: ({ row: { original: run } }) => (
      <div className="min-w-36 whitespace-normal">
        <Subject run={run} />
      </div>
    ),
  },
  {
    id: 'action',
    header: 'What happens',
    cell: ({ row: { original: run } }) => (
      <div className="flex min-w-48 flex-col gap-1 whitespace-normal wrap-anywhere">
        <span>{actionText(run.action)}</span>
        <span className="text-sm text-muted-foreground">{run.why}</span>
      </div>
    ),
  },
  {
    id: 'due',
    header: 'Planned for',
    cell: ({ row: { original: run } }) => (
      <div className="flex min-w-40 flex-col gap-1 whitespace-normal wrap-anywhere">
        <time dateTime={run.dueAt}>{formatMoment(run.dueAt)}</time>
        <span className="text-sm text-muted-foreground">{run.dueRule}</span>
      </div>
    ),
  },
  {
    id: 'state',
    header: 'State',
    cell: ({ row: { original: run } }) => (
      <div className="flex min-w-36 flex-col items-start gap-1 whitespace-normal">
        <RunState run={run} />
        <RunProblem run={run} />
      </div>
    ),
  },
  { id: 'actions', header: '', cell: ({ row }) => <RowActions run={row.original} /> },
]

const sorts: PagedSorts<'list_scheduled_runs'> = { due: 'due' }

const fixedFilters: PagedFilter<'list_scheduled_runs'>[] = [
  { id: 'state', label: 'State', options: (Object.keys(runStates) as State[]).map((value) => ({ value, label: runStates[value] })) },
  {
    id: 'due',
    label: 'Date',
    options: [
      { value: 'overdue', label: 'Overdue' },
      { value: 'upcoming', label: 'Upcoming' },
    ],
  },
]

const GROUPS_REFETCH_MS = 60_000

// A run has no history of its own: the events of its record name it.
const changesOf = { idKey: 'runId' }

/** Everything that happens by itself later, for the records the user may read. */
export default function SchedulePage() {
  usePageTitle('Schedule')
  // Runs start and become late without a change of any record, so nothing else tells the page.
  const groups = useQuery({ ...scheduleGroups, refetchInterval: GROUPS_REFETCH_MS })
  const names = groups.data
  const filters = useMemo((): PagedFilter<'list_scheduled_runs'>[] => {
    if (!names || names.length < 2) return fixedFilters
    return [...fixedFilters, { id: 'group', label: 'Group', options: names.map(({ name, label }) => ({ value: name, label })) }]
  }, [names])

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Schedule" description="What happens by itself later, when and why. Finished and cancelled actions show with a filter." />
      <ScheduleGroups groups={groups} />
      {/* The groups are a filter in the address, so the list has to wait until they are known. */}
      {groups.isPending ? (
        <ListSkeleton columns={columns} />
      ) : (
        <PagedListView
          id="schedule"
          noun="planned actions"
          searchLabel="Search the schedule"
          list={scheduledRuns}
          columns={columns}
          filters={filters}
          sorts={sorts}
          changesOf={changesOf}
          alwaysToolbar
          empty={<EmptyState icon={CalendarClockIcon} title="Nothing is planned" description="What an action plans for later appears here." />}
        />
      )}
    </div>
  )
}
