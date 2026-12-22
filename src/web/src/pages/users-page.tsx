import { UsersIcon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import { userList } from '@/api/queries'
import { ActionMenu, type MenuItem } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { Badge } from '@/components/ui/badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { historyItem } from '@/lib/history-item'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { roleNames, type Role } from '@/lib/roles'
import { useCan } from '@/lib/session-context'

type User = QueryResult<'list_users'>['items'][number]

const roles = Object.keys(roleNames) as Role[]

const columns: DataTableColumn<User>[] = [
  { accessorKey: 'name', header: 'Name' },
  {
    id: 'roles',
    header: 'Roles',
    enableSorting: false,
    cell: ({ row: { original: user } }) =>
      user.roles.length === 0 ? (
        <span className="text-muted-foreground">No role</span>
      ) : (
        <div className="flex flex-wrap gap-1">
          {roles
            .filter((role) => user.roles.includes(role))
            .map((role) => (
              <Badge key={role} variant="secondary">
                {roleNames[role]}
              </Badge>
            ))}
        </div>
      ),
  },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <UserActions user={row.original} />,
  },
]

/** Grant or revoke each role, and the user's history. */
function UserActions({ user }: { user: User }) {
  const can = useCan()
  const roleItems = can('users.manage')
    ? roles.map((role): MenuItem => {
        const name = roleNames[role]
        return user.roles.includes(role)
          ? {
              label: `Revoke ${name}`,
              action: 'revoke_role',
              destructive: true,
              dialog: (control) => (
                <PreviewConfirmDialog
                  control={control}
                  action="revoke_role"
                  input={{ userId: user.id, role }}
                  title={`Revoke ${name} from ${user.name}`}
                  done={`${name} revoked from ${user.name}`}
                  destructive
                />
              ),
            }
          : {
              label: `Grant ${name}`,
              action: 'grant_role',
              dialog: (control) => (
                <PreviewConfirmDialog
                  control={control}
                  action="grant_role"
                  input={{ userId: user.id, role }}
                  title={`Grant ${name} to ${user.name}`}
                  done={`${name} granted to ${user.name}`}
                />
              ),
            }
      })
    : []
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${user.name}`}
        subject={{ type: 'User', id: user.id }}
        items={[...roleItems, historyItem({ aggregateType: 'User', aggregateId: user.id, label: user.name }, can)]}
      />
    </div>
  )
}

const filters: PagedFilter<'list_users'>[] = [
  {
    id: 'role',
    label: 'Role',
    options: [...roles.map((role) => ({ value: role, label: roleNames[role] })), { value: 'none', label: 'No role' }],
  },
]

const sorts: PagedSorts<'list_users'> = { name: 'name' }

/** Who can use the app, and as what. A user appears here on their first sign-in. */
export default function UsersPage() {
  usePageTitle('Users')

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Users" />
      <PagedListView
        id="users"
        noun="users"
        searchLabel="Search users"
        list={userList}
        columns={columns}
        filters={filters}
        sorts={sorts}
        empty={<EmptyState icon={UsersIcon} title="No users yet" description="A user appears here on their first sign-in." />}
      />
    </div>
  )
}
