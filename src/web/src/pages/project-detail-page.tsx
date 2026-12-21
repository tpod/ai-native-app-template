import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useParams } from 'react-router'
import { ListTodoIcon } from 'lucide-react'
import { runQuery, type QueryResult } from '@/api/actions'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { InputActionForm } from '@/components/input-action-form'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { QueryView } from '@/components/query-view'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { historyItem } from '@/lib/history-item'
import type { ListFilter } from '@/lib/list-state'
import { archiveItem } from '@/lib/project-items'
import { useCan } from '@/lib/session-context'

type Task = QueryResult<'get_project'>['tasks'][number]

const searchIn = (task: Task) => [task.title]

const filters: ListFilter<Task>[] = [
  {
    id: 'done',
    label: 'Done',
    options: [
      { value: 'open', label: 'Open' },
      { value: 'done', label: 'Done' },
    ],
    valuesOf: (task) => [task.done ? 'done' : 'open'],
  },
]

/** "Complete" stays a button of its own; the rest of a task's actions are in its menu. */
function TaskMenu({ projectId, task }: { projectId: string; task: Task }) {
  const can = useCan()
  return (
    <ActionMenu
      label={`Actions for ${task.title}`}
      items={[historyItem({ aggregateType: 'Project', aggregateId: projectId, filter: { key: 'taskId', value: task.id }, label: task.title }, can)]}
    />
  )
}

export default function ProjectDetailPage() {
  const { id = '' } = useParams()
  const query = useQuery({
    queryKey: ['project', id],
    queryFn: () => runQuery('get_project', { projectId: id }),
  })
  const project = query.data && 'data' in query.data ? query.data.data : undefined
  // The domain refuses every change to an archived project, so the page offers none.
  const active = project?.status === 'active'
  const can = useCan()
  const canWrite = can('projects.write')
  const canChange = active && canWrite
  usePageTitle(project?.name)

  const columns = useMemo<DataTableColumn<Task>[]>(
    () => [
      { accessorKey: 'title', header: 'Task' },
      {
        accessorKey: 'done',
        header: 'Done',
        cell: ({ row: { original: { done } } }) => <StatusBadge tone={done ? 'success' : 'neutral'}>{done ? 'done' : 'open'}</StatusBadge>,
      },
      {
        id: 'actions',
        header: '',
        enableSorting: false,
        cell: ({ row }) => (
          <div className="flex items-center gap-2 md:justify-end">
            {canChange && !row.original.done && (
              <PreviewConfirmDialog
                action="complete_task"
                input={{ projectId: id, taskId: row.original.id }}
                title="Complete task"
                done="Task completed"
                trigger={
                  <Button size="sm" variant="outline" aria-label={`Complete ${row.original.title}`}>
                    Complete
                  </Button>
                }
              />
            )}
            <TaskMenu projectId={id} task={row.original} />
          </div>
        ),
      },
    ],
    [id, canChange],
  )

  return (
    <QueryView query={query} skeleton={<DetailSkeleton />} level={1}>
      {({ name, status, tasks }) => (
        <div className="flex flex-col gap-6">
          <PageHeader
            title={name}
            actions={
              <ActionMenu
                label={`Actions for ${name}`}
                items={[historyItem({ aggregateType: 'Project', aggregateId: id, label: name }, can), canChange && archiveItem({ id, name })]}
              />
            }
          >
            <StatusBadge tone={active ? 'success' : 'neutral'}>{status}</StatusBadge>
          </PageHeader>
          {canChange && (
            <>
              <InputActionForm
                key={name}
                action="rename_project"
                label="Name"
                initialValue={name}
                submitLabel="Rename"
                title="Rename project"
                done="Project renamed"
                field="name"
                toInput={(value) => ({ projectId: id, name: value })}
              />
              <InputActionForm
                action="add_task"
                label="New task"
                placeholder="Task title"
                submitLabel="Add task"
                title="Add task"
                done="Task added"
                field="title"
                toInput={(title) => ({ projectId: id, title })}
              />
            </>
          )}
          {!active && <p className="text-sm text-muted-foreground">This project is archived, so it can no longer be changed.</p>}
          <ListView
            id="tasks"
            noun="tasks"
            searchLabel="Search tasks"
            columns={columns}
            rows={tasks}
            searchIn={searchIn}
            filters={filters}
            empty={
              <EmptyState
                icon={ListTodoIcon}
                title="No tasks yet"
                description={canChange ? 'Add the first one with "Add task".' : undefined}
              />
            }
          />
        </div>
      )}
    </QueryView>
  )
}
