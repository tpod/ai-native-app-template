import { useQuery } from '@tanstack/react-query'
import { FolderIcon } from 'lucide-react'
import { Link, useLocation } from 'react-router'
import { runQuery, type QueryResult } from '@/api/actions'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { HistoryButton } from '@/components/history-button'
import { InputActionForm } from '@/components/input-action-form'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { QueryView } from '@/components/query-view'
import { ListSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { usePageTitle } from '@/hooks/use-page-title'
import type { ListFilter } from '@/lib/list-state'
import { useCan } from '@/lib/session-context'

type Summary = QueryResult<'list_projects'>[number]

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
  { accessorKey: 'taskCount', header: 'Tasks', numeric: true },
  { accessorKey: 'openTaskCount', header: 'Open', numeric: true },
  {
    id: 'history',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <HistoryButton aggregateType="Project" aggregateId={row.original.id} label={row.original.name} />,
  },
]

const searchIn = (project: Summary) => [project.name]

const filters: ListFilter<Summary>[] = [
  {
    id: 'status',
    label: 'Status',
    options: [
      { value: 'active', label: 'Active' },
      { value: 'archived', label: 'Archived' },
    ],
    valuesOf: (project) => [project.status],
  },
]

export default function ProjectsPage() {
  usePageTitle('Projects')
  const canWrite = useCan()('projects.write')
  const projects = useQuery({
    queryKey: ['projects'],
    queryFn: () => runQuery('list_projects', {}),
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
      <QueryView query={projects} skeleton={<ListSkeleton columns={columns} />}>
        {(rows) => (
          <ListView
            id="projects"
            noun="projects"
            searchLabel="Search projects"
            columns={columns}
            rows={rows}
            searchIn={searchIn}
            filters={filters}
            empty={
              <EmptyState
                icon={FolderIcon}
                title="No projects yet"
                description={canWrite ? 'Create the first one with "New project".' : undefined}
              />
            }
          />
        )}
      </QueryView>
    </div>
  )
}
