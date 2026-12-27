import { useId } from 'react'
import { useQuery } from '@tanstack/react-query'
import { DoorClosedIcon, LockIcon, XIcon } from 'lucide-react'
import { Link, useParams } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { buildingDetail, homeDetail, homeList } from '@/api/housing-queries'
import { userList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { FormDialog } from '@/components/form-dialog'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { QueryView } from '@/components/query-view'
import { RecentChanges } from '@/components/recent-changes'
import { RecordPicker, type Picked } from '@/components/record-picker'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { TextField } from '@/components/text-field'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { usePageTitle } from '@/hooks/use-page-title'
import { archiveBuildingItem, renameBuildingItem } from '@/lib/housing-items'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { useCan, useSession } from '@/lib/session-context'

type Building = QueryResult<'get_building'>
type Home = QueryResult<'list_homes'>['items'][number]

const columns: DataTableColumn<Home>[] = [
  {
    accessorKey: 'label',
    header: 'Home',
    cell: ({ row: { original: home } }) => (
      <Link className="font-medium underline-offset-4 hover:underline" to={`/homes/${home.id}`}>
        {home.label}
      </Link>
    ),
  },
  {
    id: 'tenants',
    header: 'Tenants',
    enableSorting: false,
    cell: ({ row: { original: { tenants } } }) =>
      tenants.length > 0 ? <span className="whitespace-normal">{tenants.join(', ')}</span> : <span className="text-muted-foreground">Empty</span>,
  },
]

const filters: PagedFilter<'list_homes'>[] = []

const sorts: PagedSorts<'list_homes'> = { label: 'label' }

const prefetch: ListPrefetch = { detail: homeDetail }

const addHome = (buildingId: string) => (
  <DialogButton
    size="sm"
    dialog={(control) => (
      <FormDialog
        control={control}
        action="add_home"
        title="Add home"
        done="Home added"
        initial={{ label: '' }}
        toInput={({ label }) => (label.trim() ? { buildingId, label } : null)}
      >
        {({ values, set, errors }) => (
          <TextField
            label="Label"
            hint="What people call it, such as “Flat 12”."
            value={values.label}
            onChange={(label) => set({ label })}
            error={errors.label}
          />
        )}
      </FormDialog>
    )}
  >
    Add home
  </DialogButton>
)

/** The homes of a building, for the people who may see them: its officers and the administrators. */
function Homes({ building }: { building: Building }) {
  const heading = useId()
  const can = useCan()
  const { user } = useSession()
  const mine = user.roles.includes('admin') || building.officers.some((officer) => officer.id === user.id)
  const canAdd = mine && can('homes.manage') && building.status === 'active' && addHome(building.id)

  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-3">
      <div className="flex min-h-8 items-center justify-between gap-2">
        <h2 id={heading} className="font-medium">
          Homes
        </h2>
        {canAdd}
      </div>
      {mine && can('homes.read') ? (
        <PagedListView
          // The homes of another building are another list, not changes to this one.
          key={building.id}
          id="homes"
          noun="homes"
          searchLabel="Search homes"
          list={homeList}
          only={{ buildingId: building.id }}
          prefetch={prefetch}
          columns={columns}
          filters={filters}
          sorts={sorts}
          empty={<EmptyState icon={DoorClosedIcon} title="No homes yet" action={canAdd} />}
        />
      ) : (
        <EmptyState icon={LockIcon} title={homesText(Number(building.homeCount))} description="Only the officers of this building see its homes." />
      )}
    </section>
  )
}

const homesText = (count: number) => (count === 1 ? '1 home' : `${count} homes`)

const describeUser = ({ name }: { name: string }) => ({ label: name })

function Officers({ building }: { building: Building }) {
  const heading = useId()
  const canManage = useCan()('buildings.manage')

  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-4 rounded-lg border p-4">
      <div className="flex min-h-8 items-center justify-between gap-2">
        <h2 id={heading} className="font-medium">
          Officers
        </h2>
        {canManage && building.status === 'active' && (
          <DialogButton
            variant="ghost"
            size="sm"
            aria-label="Add officer"
            dialog={(control) => (
              <FormDialog
                control={control}
                action="add_building_officer"
                title="Add officer"
                done="Officer added"
                description="They will see and manage the homes of this building."
                initial={{ user: null as Picked | null }}
                toInput={({ user }) => user && { buildingId: building.id, userId: user.id }}
              >
                {({ values, set, errors }) => (
                  <RecordPicker
                    label="User"
                    hint="Someone with the officer role."
                    list={userList}
                    noun="officers"
                    only={{ role: ['officer'] }}
                    describe={describeUser}
                    value={values.user}
                    onChange={(user) => set({ user }, 'userId')}
                    error={errors.userId}
                  />
                )}
              </FormDialog>
            )}
          >
            Add
          </DialogButton>
        )}
      </div>
      {building.officers.length === 0 ? (
        <p className="text-sm text-muted-foreground">Nobody is responsible for this building yet.</p>
      ) : (
        <ul className="flex flex-col gap-1 text-sm">
          {building.officers.map((officer) => (
            <li key={officer.id} className="flex min-h-8 items-center justify-between gap-2">
              <span className="min-w-0 wrap-anywhere">{officer.name}</span>
              {canManage && (
                <DialogButton
                  variant="ghost"
                  size="icon-sm"
                  aria-label={`Remove ${officer.name}`}
                  dialog={(control) => (
                    <PreviewConfirmDialog
                      control={control}
                      action="remove_building_officer"
                      input={{ buildingId: building.id, userId: officer.id }}
                      title={`Remove ${officer.name}`}
                      done="Officer removed"
                      destructive
                    />
                  )}
                >
                  <XIcon aria-hidden />
                </DialogButton>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

export default function BuildingDetailPage() {
  const { id = '' } = useParams()
  const query = useQuery(buildingDetail.query(id))
  const can = useCan()
  usePageTitle(query.data?.name)

  return (
    <QueryView query={query} skeleton={<DetailSkeleton />} level={1}>
      {(building) => (
        <div className="flex flex-col gap-6">
          <PageHeader
            title={building.name}
            description={building.address}
            actions={
              <ActionMenu
                label={`Actions for ${building.name}`}
                subject={{ type: 'Building', id }}
                items={[can('buildings.manage') && renameBuildingItem(building), can('buildings.manage') && archiveBuildingItem(building)]}
              />
            }
          >
            <StatusBadge tone={building.status === 'active' ? 'success' : 'neutral'}>{building.status}</StatusBadge>
          </PageHeader>
          {building.status === 'archived' && (
            <p className="text-sm text-muted-foreground">This building is archived, so no homes, tenants or officers can be added.</p>
          )}
          <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
            <Homes building={building} />
            <div className="flex min-w-0 flex-col gap-6">
              <Officers building={building} />
              {can('history.read') && <RecentChanges aggregateType="Building" aggregateId={id} label={building.name} />}
            </div>
          </div>
        </div>
      )}
    </QueryView>
  )
}
