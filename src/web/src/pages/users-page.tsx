import { useQuery } from '@tanstack/react-query'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { HistoryButton } from '@/components/history-button'
import { LoadError, Loading } from '@/components/load-state'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { ProblemAlert } from '@/components/problem-alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

type User = QueryResult<'list_users'>[number]
type Role = User['roles'][number]

/** One column each. A role added to the Api fails the type check here until it has a name. */
const roleNames: Record<Role, string> = { admin: 'Admin', member: 'Member', viewer: 'Viewer' }

const columns: DataTableColumn<User>[] = [
  { accessorKey: 'name', header: 'Name' },
  ...(Object.keys(roleNames) as Role[]).map(
    (role): DataTableColumn<User> => ({
      id: role,
      header: roleNames[role],
      enableSorting: false,
      cell: ({ row }) => <RoleCell user={row.original} role={role} />,
    }),
  ),
  {
    id: 'history',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <HistoryButton aggregateType="User" aggregateId={row.original.id} label={row.original.name} />,
  },
]

/** Whether the user holds the role, and the button that changes it. */
function RoleCell({ user, role }: { user: User; role: Role }) {
  const canManage = useCan()('users.manage')
  const held = user.roles.includes(role)
  const name = roleNames[role]
  return (
    <div className="flex items-center gap-2">
      {held && <Badge variant="secondary">Yes</Badge>}
      {!canManage ? null : held ? (
        // The keys keep an open "Grant" dialog from turning into a "Revoke" one when the list refetches.
        <PreviewConfirmDialog
          key="revoke"
          action="revoke_role"
          input={{ userId: user.id, role }}
          title={`Revoke ${name} from ${user.name}`}
          done={`${name} revoked from ${user.name}`}
          destructive
          trigger={
            <Button size="sm" variant="outline" aria-label={`Revoke ${name} from ${user.name}`}>
              Revoke
            </Button>
          }
        />
      ) : (
        <PreviewConfirmDialog
          key="grant"
          action="grant_role"
          input={{ userId: user.id, role }}
          title={`Grant ${name} to ${user.name}`}
          done={`${name} granted to ${user.name}`}
          trigger={
            <Button size="sm" variant="ghost" aria-label={`Grant ${name} to ${user.name}`}>
              Grant
            </Button>
          }
        />
      )}
    </div>
  )
}

/** Who can use the app, and as what. A user appears here on their first sign-in. */
export default function UsersPage() {
  usePageTitle('Users')
  const { data, error, refetch } = useQuery({
    queryKey: ['users'],
    queryFn: () => runQuery('list_users', {}),
  })

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-2xl font-semibold">Users</h1>
      {error && <LoadError error={error} onRetry={refetch} />}
      {!data ? (
        !error && <Loading />
      ) : 'problem' in data ? (
        <ProblemAlert problem={data.problem} />
      ) : (
        <DataTable columns={columns} data={data.data} emptyText="No users yet." />
      )}
    </div>
  )
}
