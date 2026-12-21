import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useLocation, useParams } from 'react-router'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { HistoryButton } from '@/components/history-button'
import { InputActionForm } from '@/components/input-action-form'
import { LoadError, Loading } from '@/components/load-state'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { ProblemAlert } from '@/components/problem-alert'
import { StatusBadge } from '@/components/status-badge'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

type Task = QueryResult<'get_project'>['tasks'][number]

export default function ProjectDetailPage() {
  const { id = '' } = useParams()
  const listSearch = (useLocation().state as { listSearch?: string } | null)?.listSearch ?? ''
  const { data, error, refetch } = useQuery({
    queryKey: ['project', id],
    queryFn: () => runQuery('get_project', { projectId: id }),
  })
  const project = data && 'data' in data ? data.data : undefined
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

  if (!data) return error ? <LoadError error={error} onRetry={refetch} /> : <Loading />
  if ('problem' in data) {
    return (
      <div className="space-y-4">
        <ProblemAlert problem={data.problem} />
        <Link className="underline" to={`/${listSearch}`}>Back to projects</Link>
      </div>
    )
  }
  const { name, status, tasks } = data.data

  return (
    <div className="space-y-6">
      {error && <LoadError error={error} onRetry={refetch} />}
      <Link className="text-sm text-muted-foreground underline-offset-4 hover:underline" to={`/${listSearch}`}>
        ← Projects
      </Link>
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-center gap-3">
          <h1 className="text-2xl font-semibold wrap-anywhere">{name}</h1>
          <HistoryButton aggregateType="Project" aggregateId={id} label={name} />
          <StatusBadge tone={active ? 'success' : 'neutral'}>{status}</StatusBadge>
        </div>
        {canChange && (
          <PreviewConfirmDialog
            action="archive_project"
            input={{ projectId: id }}
            title="Archive project"
            done="Project archived"
            destructive
            trigger={<Button variant="destructive">Archive</Button>}
          />
        )}
      </div>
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
  )
}
