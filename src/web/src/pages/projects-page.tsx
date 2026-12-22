import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useLocation, useSearchParams } from 'react-router'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { HistoryButton } from '@/components/history-button'
import { InputActionForm } from '@/components/input-action-form'
import { LoadError, Loading } from '@/components/load-state'
import { PageHeader } from '@/components/page-header'
import { ProblemAlert } from '@/components/problem-alert'
import { StatusBadge } from '@/components/status-badge'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

type Status = 'active' | 'archived' | null
type Summary = QueryResult<'list_projects'>['items'][number]

/** Passes the list's filter along, so the project page can link back to the same list. */
function ProjectLink({ project }: { project: Summary }) {
  const { search } = useLocation()
  return (
    <Link className="font-medium underline-offset-4 hover:underline" to={`/projects/${project.id}`} state={{ listSearch: search }}>
      {project.name}
    </Link>
  )
}

const columns: DataTableColumn<Summary>[] = [
  { accessorKey: 'name', header: 'Name', cell: ({ row }) => <ProjectLink project={row.original} /> },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => <StatusBadge tone={status === 'active' ? 'success' : 'neutral'}>{status}</StatusBadge>,
  },
  { accessorKey: 'taskCount', header: 'Tasks' },
  { accessorKey: 'openTaskCount', header: 'Open' },
  {
    id: 'history',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <HistoryButton aggregateType="Project" aggregateId={row.original.id} label={row.original.name} />,
  },
]

const filters: { label: string; value: Status }[] = [
  { label: 'All', value: null },
  { label: 'Active', value: 'active' },
  { label: 'Archived', value: 'archived' },
]

export default function ProjectsPage() {
  usePageTitle('Projects')
  const canWrite = useCan()('projects.write')
  // In the URL, so going back to the list, reloading it and sharing it keep the filter.
  const [params, setParams] = useSearchParams()
  const status = filters.find((f) => f.value === params.get('status'))?.value ?? null
  const { data, error, refetch, isPlaceholderData } = useQuery({
    queryKey: ['projects', status],
    queryFn: () => runQuery('list_projects', { status: status ? [status] : null }),
    placeholderData: keepPreviousData,
  })

  return (
    <div className="flex flex-col gap-4">
      <PageHeader
        title="Projects"
        actions={
          canWrite && (
            <InputActionForm
              action="create_project"
              label="New project"
              placeholder="Project name"
              submitLabel="New project"
              title="Create project"
              done="Project created"
              field="name"
              toInput={(name) => ({ name })}
            />
          )
        }
      />
      <div role="group" aria-label="Filter by status" className="flex gap-2">
        {filters.map((f) => (
          <Button
            key={f.label}
            size="sm"
            variant={f.value === status ? 'default' : 'outline'}
            aria-pressed={f.value === status}
            onClick={() => setParams(f.value ? { status: f.value } : {}, { replace: true })}
          >
            {f.label}
          </Button>
        ))}
      </div>
      {error && <LoadError error={error} onRetry={refetch} />}
      {!data ? (
        !error && <Loading />
      ) : 'problem' in data ? (
        <ProblemAlert problem={data.problem} />
      ) : (
        <DataTable
          columns={columns}
          data={data.data.items}
          emptyText={status ? `No ${status} projects.` : 'No projects yet.'}
          stale={isPlaceholderData}
        />
      )}
    </div>
  )
}
