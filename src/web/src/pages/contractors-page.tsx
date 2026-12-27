import { ArrowRightIcon, HardHatIcon } from 'lucide-react'
import { Link, useLocation } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { contractorDetail, contractorList } from '@/api/housing-queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { FormDialog } from '@/components/form-dialog'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { StatusBadge } from '@/components/status-badge'
import { TextField } from '@/components/text-field'
import { ValidUntil } from '@/components/valid-until'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { usePageTitle } from '@/hooks/use-page-title'
import { suspendItem } from '@/lib/contractor-items'
import { historyItem } from '@/lib/history-item'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { useCan } from '@/lib/session-context'

type Summary = QueryResult<'list_contractors'>['items'][number]

/** Passes the list's filter along, so the contractor's page can link back to the same list. */
function ContractorLink({ contractor }: { contractor: Summary }) {
  const { search } = useLocation()
  return (
    <Link className="font-medium underline-offset-4 hover:underline" to={`/contractors/${contractor.id}`} state={{ listSearch: search }}>
      {contractor.name}
    </Link>
  )
}

function ContractorActions({ contractor }: { contractor: Summary }) {
  const can = useCan()
  const { search } = useLocation()
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${contractor.name}`}
        subject={{ type: 'Contractor', id: contractor.id }}
        items={[
          { label: 'Open', icon: ArrowRightIcon, to: `/contractors/${contractor.id}`, state: { listSearch: search } },
          historyItem({ aggregateType: 'Contractor', aggregateId: contractor.id, label: contractor.name }, can),
          can('contractors.manage') && suspendItem(contractor),
        ]}
      />
    </div>
  )
}

const covered = (date: string | null) => (date ? <ValidUntil date={date} /> : <span className="text-muted-foreground">None</span>)

const columns: DataTableColumn<Summary>[] = [
  { accessorKey: 'name', header: 'Name', cell: ({ row }) => <ContractorLink contractor={row.original} /> },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => <StatusBadge tone={status === 'active' ? 'success' : 'warning'}>{status}</StatusBadge>,
  },
  { accessorKey: 'gasRegisteredUntil', header: 'Gas until', cell: ({ row }) => covered(row.original.gasRegisteredUntil) },
  { accessorKey: 'insuredUntil', header: 'Insured until', cell: ({ row }) => covered(row.original.insuredUntil) },
  { accessorKey: 'openJobs', header: 'Open jobs' },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <ContractorActions contractor={row.original} />,
  },
]

const filters: PagedFilter<'list_contractors'>[] = [
  {
    id: 'status',
    label: 'Status',
    options: [
      { value: 'active', label: 'Active' },
      { value: 'suspended', label: 'Suspended' },
    ],
  },
]

const sorts: PagedSorts<'list_contractors'> = { name: 'name', status: 'status' }

/** In the header, and in the list while it is empty. */
const newContractor = (
  <DialogButton
    dialog={(control) => (
      <FormDialog
        control={control}
        action="create_contractor"
        title="Add contractor"
        done="Contractor added"
        initial={{ name: '' }}
        toInput={({ name }) => (name.trim() ? { name } : null)}
      >
        {({ values, set, errors }) => (
          <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
        )}
      </FormDialog>
    )}
  >
    New contractor
  </DialogButton>
)

const prefetch: ListPrefetch = { detail: contractorDetail }

export default function ContractorsPage() {
  usePageTitle('Contractors')
  const canManage = useCan()('contractors.manage')

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Contractors" actions={canManage && newContractor} />
      <PagedListView
        id="contractors"
        noun="contractors"
        searchLabel="Search contractors"
        list={contractorList}
        prefetch={prefetch}
        columns={columns}
        filters={filters}
        sorts={sorts}
        empty={<EmptyState icon={HardHatIcon} title="No contractors yet" action={canManage && newContractor} />}
      />
    </div>
  )
}
