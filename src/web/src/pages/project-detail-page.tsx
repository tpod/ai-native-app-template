import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useParams } from 'react-router'
import { ListTodoIcon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import { projectDetail } from '@/api/project-queries'
import { settingList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { InputActionForm } from '@/components/input-action-form'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { QueryView } from '@/components/query-view'
import { DetailSkeleton } from '@/components/skeletons'
import { RecentChanges } from '@/components/recent-changes'
import { StatusBadge } from '@/components/status-badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { historyItem } from '@/lib/history-item'
import type { ListFilter } from '@/lib/list-state'
import { archiveItem, openTaskLimit, openTaskLimitItem, renameItem, standardOpenTaskLimitItem } from '@/lib/project-items'
import { useCan } from '@/lib/session-context'

type Task = QueryResult<'get_project'>['tasks'][number]

const changesOf = { type: 'Project', idKey: 'taskId' }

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
  const query = useQuery(projectDetail.query(id))
  const project = query.data
  // The domain refuses every change to an archived project. The page says so once; its menu says it at each item.
  const active = project?.status === 'active'
  const can = useCan()
  const canWrite = can('projects.write')
  const canChange = active && canWrite
  // Each setting has a permission of its own, so the server says who may change this project's limit.
  const settings = useQuery({ ...settingList({ level: 'project', scopeId: id }), enabled: can('settings.read') })
  const canChangeLimit = settings.data?.some((s) => s.name === openTaskLimit.name && s.canChange.scope === true) ?? false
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
              <DialogButton
                size="sm"
                variant="outline"
                aria-label={`Complete ${row.original.title}`}
                dialog={(control) => (
                  <PreviewConfirmDialog
                    control={control}
                    action="complete_task"
                    input={{ projectId: id, taskId: row.original.id }}
                    title="Complete task"
                    done="Task completed"
                  />
                )}
              >
                Complete
              </DialogButton>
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
                subject={{ type: 'Project', id }}
                items={[
                  canWrite && renameItem({ id, name, status }),
                  canChangeLimit && openTaskLimitItem({ id, name, status }),
                  canChangeLimit && standardOpenTaskLimitItem({ id, name, status }),
                  canWrite && archiveItem({ id, name, status }),
                ]}
              />
            }
          >
            <StatusBadge tone={active ? 'success' : 'neutral'}>{status}</StatusBadge>
          </PageHeader>
          <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
            <div className="flex min-w-0 flex-col gap-6">
              {canChange && (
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
              )}
              {!active && <p className="text-sm text-muted-foreground">This project is archived, so it can no longer be changed.</p>}
              <ListView
                // The tasks of another project are another list, not changes to this one.
                key={id}
                id="tasks"
                changesOf={changesOf}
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
            {can('history.read') && <RecentChanges aggregateType="Project" aggregateId={id} label={name} />}
          </div>
        </div>
      )}
    </QueryView>
  )
}
