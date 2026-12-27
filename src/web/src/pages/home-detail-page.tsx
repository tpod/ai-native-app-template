import { useId, useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { UserIcon, WrenchIcon } from 'lucide-react'
import { Link, useParams } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { homeDetail, peopleList } from '@/api/housing-queries'
import type { DataTableColumn } from '@/components/data-table'
import { DateField } from '@/components/date-field'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { FormDialog } from '@/components/form-dialog'
import { HistoryButton } from '@/components/history-button'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { QueryView } from '@/components/query-view'
import { RecentChanges } from '@/components/recent-changes'
import { RecordPicker, type Picked } from '@/components/record-picker'
import { RepairList } from '@/components/repair-list'
import { ReportRepair } from '@/components/report-repair'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { formatDate, today } from '@/lib/app-time'
import type { ListFilter } from '@/lib/list-state'
import { useCan } from '@/lib/session-context'

type Tenancy = QueryResult<'get_home'>['tenancies'][number]

const changesOf = { type: 'Home', idKey: 'tenancyId' }

const searchIn = (tenancy: Tenancy) => [tenancy.tenantName]

const filters: ListFilter<Tenancy>[] = [
  {
    id: 'lives',
    label: 'Lives here',
    options: [
      { value: 'now', label: 'Now' },
      { value: 'before', label: 'Before' },
    ],
    valuesOf: (tenancy) => [tenancy.to === null ? 'now' : 'before'],
  },
]

const describePerson = ({ name }: { name: string }) => ({ label: name })

const moveIn = (homeId: string, label: string) => (
  <DialogButton
    dialog={(control) => (
      <FormDialog
        control={control}
        action="move_in_tenant"
        title={`Move into ${label}`}
        done="Tenant moved in"
        description="They will see this home and can report repairs for it."
        initial={{ tenant: null as Picked | null, from: today() }}
        toInput={({ tenant, from }) => (tenant && from ? { homeId, tenantId: tenant.id, from } : null)}
      >
        {({ values, set, errors }) => (
          <>
            <RecordPicker
              label="Tenant"
              hint="Someone with the tenant role."
              list={peopleList}
              noun="tenants"
              describe={describePerson}
              value={values.tenant}
              onChange={(tenant) => set({ tenant }, 'tenantId')}
              error={errors.tenantId}
            />
            <DateField label="First day" value={values.from} onChange={(from) => set({ from })} error={errors.from} />
          </>
        )}
      </FormDialog>
    )}
  >
    Move in tenant
  </DialogButton>
)

const moveOut = (homeId: string, { tenantId, tenantName }: Tenancy) => (
  <DialogButton
    size="sm"
    variant="outline"
    aria-label={`Move out ${tenantName}`}
    dialog={(control) => (
      <FormDialog
        control={control}
        action="move_out_tenant"
        title={`Move out ${tenantName}`}
        done="Tenant moved out"
        description="They will no longer see this home."
        destructive
        initial={{ to: today() }}
        toInput={({ to }) => (to ? { homeId, tenantId, to } : null)}
      >
        {({ values, set, errors }) => <DateField label="Last day" value={values.to} onChange={(to) => set({ to })} error={errors.to} />}
      </FormDialog>
    )}
  >
    Move out
  </DialogButton>
)

/** @param tenants The people this user may report a repair for. */
function Repairs({ homeId, label, tenants }: { homeId: string; label: string; tenants: Tenancy[] }) {
  const heading = useId()
  const report = tenants.length > 0 && (
    <ReportRepair homes={[{ id: homeId, label }]} tenants={tenants.map(({ tenantId, tenantName }) => ({ id: tenantId, label: tenantName }))} />
  )
  return (
    <section aria-labelledby={heading} className="flex flex-col gap-3">
      <div className="flex min-h-8 items-center justify-between gap-2">
        <h2 id={heading} className="font-medium">
          Repairs
        </h2>
        {report}
      </div>
      <RepairList key={homeId} id="home-repairs" only={{ homeId }} empty={<EmptyState icon={WrenchIcon} title="No repairs yet" action={report} />} />
    </section>
  )
}

export default function HomeDetailPage() {
  const { id = '' } = useParams()
  const tenantsHeading = useId()
  const query = useQuery(homeDetail.query(id))
  const can = useCan()
  // The server says which homes are this officer's: they may also see the one they live in.
  const canManage = can('homes.manage') && query.data?.canManage === true
  usePageTitle(query.data?.label)

  const columns = useMemo<DataTableColumn<Tenancy>[]>(
    () => [
      { accessorKey: 'tenantName', header: 'Tenant' },
      { accessorKey: 'from', header: 'First day', cell: ({ row }) => formatDate(row.original.from) },
      {
        accessorKey: 'to',
        header: 'Last day',
        cell: ({ row: { original: { to } } }) => (to === null ? <StatusBadge tone="success">lives here</StatusBadge> : formatDate(to)),
      },
      {
        id: 'actions',
        header: '',
        enableSorting: false,
        cell: ({ row: { original: tenancy } }) => (
          <div className="flex items-center gap-1 md:justify-end">
            {canManage && tenancy.to === null && moveOut(id, tenancy)}
            <HistoryButton aggregateType="Home" aggregateId={id} filter={{ key: 'tenancyId', value: tenancy.id }} label={tenancy.tenantName} />
          </div>
        ),
      },
    ],
    [id, canManage],
  )

  return (
    <QueryView query={query} skeleton={<DetailSkeleton />} level={1}>
      {({ label, buildingId, buildingName, buildingArchived, tenancies }) => (
        <div className="flex flex-col gap-6">
          <PageHeader title={label} actions={canManage && !buildingArchived && moveIn(id, label)}>
            <Link className="text-sm underline underline-offset-4" to={`/buildings/${buildingId}`}>
              {buildingName}
            </Link>
          </PageHeader>
          {buildingArchived && <p className="text-sm text-muted-foreground">The building is archived, so nobody can move in.</p>}
          <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
            <div className="flex min-w-0 flex-col gap-6">
              <section aria-labelledby={tenantsHeading} className="flex flex-col gap-3">
                <h2 id={tenantsHeading} className="flex min-h-8 items-center font-medium">
                  Tenants
                </h2>
                <ListView
                  // The tenants of another home are another list, not changes to this one.
                  key={id}
                  id="tenancies"
                  changesOf={changesOf}
                  noun="tenants"
                  searchLabel="Search tenants"
                  columns={columns}
                  rows={tenancies}
                  searchIn={searchIn}
                  filters={filters}
                  empty={<EmptyState icon={UserIcon} title="Nobody has lived here yet" />}
                />
              </section>
              {can('repairs.read') && (
                <Repairs homeId={id} label={label} tenants={canManage && can('repairs.report') ? tenancies.filter(({ to }) => to === null) : []} />
              )}
            </div>
            {can('history.read') && <RecentChanges aggregateType="Home" aggregateId={id} label={label} />}
          </div>
        </div>
      )}
    </QueryView>
  )
}
