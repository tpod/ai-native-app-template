import type { ReactNode } from 'react'
import { Link, useLocation } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { workOrderDetail, workOrderList } from '@/api/housing-queries'
import type { DataTableColumn } from '@/components/data-table'
import { Deadline } from '@/components/deadline'
import { PagedListView } from '@/components/paged-list-view'
import { StatusBadge } from '@/components/status-badge'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { formatAmount } from '@/lib/amount'
import { formatMoment } from '@/lib/app-time'
import { jobStatuses, optionsOf } from '@/lib/housing-labels'
import { isOpenJob } from '@/lib/job-items'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'

type Summary = QueryResult<'list_work_orders'>['items'][number]

/** From the list of all jobs, passes its filter along, so the job's page can link back to the same list. */
function JobLink({ job, children }: { job: Summary; children: ReactNode }) {
  const { pathname, search } = useLocation()
  return (
    <Link
      className="font-medium whitespace-normal underline-offset-4 hover:underline"
      to={`/jobs/${job.id}`}
      state={pathname === '/jobs' ? { listSearch: search } : undefined}
    >
      {children}
    </Link>
  )
}

const none = <span className="text-muted-foreground">None</span>

const place: DataTableColumn<Summary> = {
  accessorKey: 'homeLabel',
  header: 'Home',
  cell: ({ row: { original } }) => (
    <JobLink job={original}>
      {original.homeLabel}, {original.buildingName}
    </JobLink>
  ),
}

const rest: DataTableColumn<Summary>[] = [
  { accessorKey: 'visitAt', header: 'Visit', cell: ({ row: { original: { visitAt } } }) => (visitAt ? formatMoment(visitAt) : none) },
  {
    accessorKey: 'dueAt',
    header: 'Deadline',
    // A finished job is not late, whatever its deadline was.
    cell: ({ row: { original: job } }) => (job.dueAt && isOpenJob(job) ? <Deadline duty="Finish" at={job.dueAt} wholeDay={job.dueOn !== null} /> : none),
  },
  { accessorKey: 'estimate', header: 'Estimate', cell: ({ row }) => formatAmount(row.original.estimate) },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => <StatusBadge tone={status === 'done' ? 'success' : 'neutral'}>{jobStatuses[status]}</StatusBadge>,
  },
]

const contractor: DataTableColumn<Summary> = { accessorKey: 'contractorName', header: 'Contractor' }

const everywhere = [place, contractor, ...rest]
const ofOneContractor = [place, ...rest]
/** The home is that of the repair, so the contractor names the row. */
const ofOneRepair: DataTableColumn<Summary>[] = [
  { ...contractor, cell: ({ row: { original } }) => <JobLink job={original}>{original.contractorName}</JobLink> },
  ...rest,
]

const filters: PagedFilter<'list_work_orders'>[] = [
  {
    id: 'deadline',
    label: 'Deadline',
    options: [
      { value: 'overdue', label: 'Overdue' },
      { value: 'upcoming', label: 'Upcoming' },
      { value: 'none', label: 'None' },
    ],
  },
  { id: 'status', label: 'Status', options: optionsOf(jobStatuses) },
]

const sorts: PagedSorts<'list_work_orders'> = { dueAt: 'deadline', visitAt: 'visit' }

const prefetch: ListPrefetch = { detail: workOrderDetail }

type Props = {
  /** Names the list in this browser's settings. */
  id: string
  /** The jobs of one repair or one contractor. All that the user may see without it. */
  only?: { repairId: string } | { contractorId: string }
  empty: ReactNode
}

/** Jobs, the nearest deadline first. */
export function JobList({ id, only, empty }: Props) {
  return (
    <PagedListView
      id={id}
      noun="jobs"
      searchLabel="Search instructions"
      list={workOrderList}
      only={only}
      // The page of a contractor lists its certificates too.
      prefix={only ? 'jobs.' : undefined}
      prefetch={prefetch}
      columns={!only ? everywhere : 'repairId' in only ? ofOneRepair : ofOneContractor}
      filters={filters}
      sorts={sorts}
      empty={empty}
    />
  )
}
