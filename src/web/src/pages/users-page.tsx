import { useQuery } from '@tanstack/react-query'
import { UsersIcon } from 'lucide-react'
import { runQuery, type QueryResult } from '@/api/actions'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { HistoryButton } from '@/components/history-button'
import { ListView } from '@/components/list-view'
import { QueryView } from '@/components/query-view'
import { ListSkeleton } from '@/components/skeletons'
import { PageHeader } from '@/components/page-header'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { roleNames, type Role } from '@/lib/roles'
import type { ListFilter } from '@/lib/list-state'
import { useCan } from '@/lib/session-context'

type User = QueryResult<'list_users'>[number]

const columns: DataTableColumn<User>[] = [
  { accessorKey: 'name', header: 'Name' },
  // One column for each role.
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

const searchIn = (user: User) => [user.name]

const filters: ListFilter<User>[] = [
  {
    id: 'role',
    label: 'Role',
    options: [
      ...(Object.keys(roleNames) as Role[]).map((role) => ({ value: role, label: roleNames[role] })),
      { value: 'none', label: 'No role' },
    ],
    valuesOf: (user) => (user.roles.length > 0 ? user.roles : ['none']),
  },
]

/** Who can use the app, and as what. A user appears here on their first sign-in. */
export default function UsersPage() {
  usePageTitle('Users')
  const users = useQuery({
    queryKey: ['users'],
    queryFn: () => runQuery('list_users', {}),
  })

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Users" />
      <QueryView query={users} skeleton={<ListSkeleton columns={columns} />}>
        {(rows) => (
          <ListView
            id="users"
            noun="users"
            searchLabel="Search users"
            columns={columns}
            rows={rows}
            searchIn={searchIn}
            filters={filters}
            empty={<EmptyState icon={UsersIcon} title="No users yet" description="A user appears here on their first sign-in." />}
          />
        )}
      </QueryView>
    </div>
  )
}
