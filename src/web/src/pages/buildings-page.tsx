import { ArrowRightIcon, Building2Icon } from 'lucide-react'
import { Link, useLocation } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { buildingDetail, buildingList } from '@/api/housing-queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { FormDialog } from '@/components/form-dialog'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { StatusBadge } from '@/components/status-badge'
import { TextField } from '@/components/text-field'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { usePageTitle } from '@/hooks/use-page-title'
import { historyItem } from '@/lib/history-item'
import { archiveBuildingItem, renameBuildingItem } from '@/lib/housing-items'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { useCan } from '@/lib/session-context'

type Summary = QueryResult<'list_buildings'>['items'][number]

/** Passes the list's filter along, so the building's page can link back to the same list. */
function BuildingLink({ building }: { building: Summary }) {
  const { search } = useLocation()
  return (
    <Link className="font-medium underline-offset-4 hover:underline" to={`/buildings/${building.id}`} state={{ listSearch: search }}>
      {building.name}
    </Link>
  )
}

function BuildingActions({ building }: { building: Summary }) {
  const can = useCan()
  const { search } = useLocation()
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${building.name}`}
        subject={{ type: 'Building', id: building.id }}
        items={[
          { label: 'Open', icon: ArrowRightIcon, to: `/buildings/${building.id}`, state: { listSearch: search } },
          historyItem({ aggregateType: 'Building', aggregateId: building.id, label: building.name }, can),
          can('buildings.manage') && renameBuildingItem(building),
          can('buildings.manage') && archiveBuildingItem(building),
        ]}
      />
    </div>
  )
}

const columns: DataTableColumn<Summary>[] = [
  { accessorKey: 'name', header: 'Name', cell: ({ row }) => <BuildingLink building={row.original} /> },
  { accessorKey: 'address', header: 'Address' },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => <StatusBadge tone={status === 'active' ? 'success' : 'neutral'}>{status}</StatusBadge>,
  },
  { accessorKey: 'homeCount', header: 'Homes', numeric: true },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <BuildingActions building={row.original} />,
  },
]

const filters: PagedFilter<'list_buildings'>[] = [
  {
    id: 'status',
    label: 'Status',
    options: [
      { value: 'active', label: 'Active' },
      { value: 'archived', label: 'Archived' },
    ],
  },
]

const sorts: PagedSorts<'list_buildings'> = { name: 'name', status: 'status' }

/** In the header, and in the list while it is empty. */
const newBuilding = (
  <DialogButton
    dialog={(control) => (
      <FormDialog
        control={control}
        action="create_building"
        title="Create building"
        done="Building created"
        initial={{ name: '', address: '' }}
        toInput={({ name, address }) => (name.trim() && address.trim() ? { name, address } : null)}
      >
        {({ values, set, errors }) => (
          <>
            <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
            <TextField label="Address" value={values.address} onChange={(address) => set({ address })} error={errors.address} />
          </>
        )}
      </FormDialog>
    )}
  >
    New building
  </DialogButton>
)

const prefetch: ListPrefetch = { detail: buildingDetail, rows: 'filtered' }

export default function BuildingsPage() {
  usePageTitle('Buildings')
  const canManage = useCan()('buildings.manage')

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Buildings" actions={canManage && newBuilding} />
      <PagedListView
        id="buildings"
        noun="buildings"
        searchLabel="Search buildings"
        list={buildingList}
        prefetch={prefetch}
        columns={columns}
        filters={filters}
        sorts={sorts}
        empty={<EmptyState icon={Building2Icon} title="No buildings yet" action={canManage && newBuilding} />}
      />
    </div>
  )
}
