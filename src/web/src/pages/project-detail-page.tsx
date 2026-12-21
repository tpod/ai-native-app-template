import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useParams } from 'react-router'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { HistoryButton } from '@/components/history-button'
import { InputActionForm } from '@/components/input-action-form'
import { PageHeader } from '@/components/page-header'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { QueryView } from '@/components/query-view'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

type Task = QueryResult<'get_project'>['tasks'][number]

export default function ProjectDetailPage() {
  const { id = '' } = useParams()
  const query = useQuery({
    queryKey: ['project', id],
    queryFn: () => runQuery('get_project', { projectId: id }),
  })
  const project = query.data && 'data' in query.data ? query.data.data : undefined
  // The domain refuses every change to an archived project, so the page offers none.
  const active = project?.status === 'active'
  const canWrite = useCan()('projects.write')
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
            <HistoryButton
              aggregateType="Project"
              aggregateId={id}
              filter={{ key: 'taskId', value: row.original.id }}
              label={row.original.title}
            />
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
              canChange && (
                <PreviewConfirmDialog
                  action="archive_project"
                  input={{ projectId: id }}
                  title="Archive project"
                  done="Project archived"
                  destructive
                  trigger={<Button variant="destructive">Archive</Button>}
                />
              )
            }
          >
            <StatusBadge tone={active ? 'success' : 'neutral'}>{status}</StatusBadge>
            <HistoryButton aggregateType="Project" aggregateId={id} label={name} />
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
          <DataTable columns={columns} data={tasks} emptyText="No tasks yet." />
        </div>
      )}
    </QueryView>
  )
}
