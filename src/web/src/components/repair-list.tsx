import type { ReactNode } from 'react'
import { Link, useLocation } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { repairDetail, repairList } from '@/api/housing-queries'
import type { DataTableColumn } from '@/components/data-table'
import { Deadline } from '@/components/deadline'
import { PagedListView } from '@/components/paged-list-view'
import { StatusBadge } from '@/components/status-badge'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { formatDay } from '@/lib/app-time'
import { optionsOf, repairCategories, repairDuties, repairStatuses, repairUrgencies } from '@/lib/housing-labels'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'

type Summary = QueryResult<'list_repairs'>['items'][number]

/** Passes the list's filter along, so the repair's page can link back to the same list. */
function RepairLink({ repair }: { repair: Summary }) {
  const { pathname, search } = useLocation()
  // The way back leads to a list of repairs, so what the page of a home was filtered by does not go along.
  const state = pathname.startsWith('/homes/') ? undefined : { listSearch: search }
  return (
    <Link className="font-medium underline-offset-4 hover:underline" to={`/repairs/${repair.id}`} state={state}>
      {repairCategories[repair.category]}
    </Link>
  )
}

function Deadlines({ repair: { dueFor, dueAt, dueOn, findingsDueAt } }: { repair: Summary }) {
  if (!dueAt && !findingsDueAt) return <span className="text-muted-foreground">None</span>
  return (
    <div className="flex flex-col gap-1">
      {dueFor && dueAt && <Deadline duty={repairDuties[dueFor]} at={dueAt} wholeDay={dueOn !== null} />}
      {findingsDueAt && <Deadline duty="Send findings" at={findingsDueAt} wholeDay />}
    </div>
  )
}

const problem: DataTableColumn<Summary> = { accessorKey: 'category', header: 'Problem', cell: ({ row }) => <RepairLink repair={row.original} /> }

const home: DataTableColumn<Summary> = {
  accessorKey: 'homeLabel',
  header: 'Home',
  cell: ({ row: { original } }) => (
    <span className="whitespace-normal">
      {original.homeLabel}, {original.buildingName}
    </span>
  ),
}

const rest: DataTableColumn<Summary>[] = [
  {
    accessorKey: 'urgency',
    header: 'Urgency',
    cell: ({ row: { original: { urgency } } }) => (urgency ? repairUrgencies[urgency] : <span className="text-muted-foreground">Not assessed</span>),
  },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => <StatusBadge tone={status === 'closed' ? 'success' : 'neutral'}>{repairStatuses[status]}</StatusBadge>,
  },
  { accessorKey: 'reportedAt', header: 'Reported', cell: ({ row }) => formatDay(row.original.reportedAt) },
  { id: 'deadline', header: 'Deadline', cell: ({ row }) => <Deadlines repair={row.original} /> },
]

const everywhere = [problem, home, ...rest]
const inOneHome = [problem, ...rest]

const filters: PagedFilter<'list_repairs'>[] = [
  {
    id: 'deadline',
    label: 'Deadline',
    options: [
      { value: 'overdue', label: 'Overdue' },
      { value: 'upcoming', label: 'Upcoming' },
      { value: 'none', label: 'None' },
    ],
  },
  { id: 'urgency', label: 'Urgency', options: [...optionsOf(repairUrgencies), { value: 'not_assessed', label: 'Not assessed' }] },
  { id: 'status', label: 'Status', options: optionsOf(repairStatuses) },
]

const sorts: PagedSorts<'list_repairs'> = { deadline: 'deadline', reportedAt: 'reported' }

const prefetch: ListPrefetch = { detail: repairDetail }

type Props = {
  /** Names the list in this browser's settings. */
  id: string
  /** The repairs of one home, or only the user's own. All that the user may see without it. */
  only?: { homeId: string } | { mine: true }
  empty: ReactNode
}

/** Repairs, the nearest deadline first. */
export function RepairList({ id, only, empty }: Props) {
  const ofOneHome = only !== undefined && 'homeId' in only
  return (
    <PagedListView
      id={id}
      noun="repairs"
      searchLabel="Search descriptions"
      list={repairList}
      only={only}
      // The page of a home lists its tenants too.
      prefix={ofOneHome ? 'repairs.' : undefined}
      prefetch={prefetch}
      columns={ofOneHome ? inOneHome : everywhere}
      filters={filters}
      sorts={sorts}
      empty={empty}
    />
  )
}
