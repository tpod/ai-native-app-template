import { useQuery } from '@tanstack/react-query'
import { ArrowRightIcon, FolderIcon } from 'lucide-react'
import { Link, useLocation } from 'react-router'
import { runQuery, type QueryResult } from '@/api/actions'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { FormDialog } from '@/components/form-dialog'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { QueryView } from '@/components/query-view'
import { ListSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { TextField } from '@/components/text-field'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { historyItem } from '@/lib/history-item'
import type { ListFilter } from '@/lib/list-state'
import { archiveItem, renameItem } from '@/lib/project-items'
import { useCan } from '@/lib/session-context'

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
  { accessorKey: 'taskCount', header: 'Tasks', numeric: true },
  { accessorKey: 'openTaskCount', header: 'Open', numeric: true },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <ProjectActions project={row.original} />,
  },
]

function ProjectActions({ project }: { project: Summary }) {
  const can = useCan()
  const { search } = useLocation()
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${project.name}`}
        items={[
          { label: 'Open', icon: ArrowRightIcon, to: `/projects/${project.id}`, state: { listSearch: search } },
          historyItem({ aggregateType: 'Project', aggregateId: project.id, label: project.name }, can),
          project.status === 'active' && can('projects.write') && renameItem(project),
          project.status === 'active' && can('projects.write') && archiveItem(project),
        ]}
      />
    </div>
  )
}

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
            <FormDialog
              action="create_project"
              title="Create project"
              done="Project created"
              initial={{ name: '' }}
              toInput={({ name }) => (name.trim() ? { name } : null)}
              trigger={<Button>New project</Button>}
            >
              {({ values, set, errors }) => (
                <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
              )}
            </FormDialog>
          )
        }
      />
      <QueryView query={projects} skeleton={<ListSkeleton columns={columns} />}>
        {({ items }) => (
          <ListView
            id="projects"
            noun="projects"
            searchLabel="Search projects"
            columns={columns}
            rows={items}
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
