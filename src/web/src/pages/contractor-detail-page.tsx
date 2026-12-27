import { useId, useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { BadgeCheckIcon, ClipboardListIcon } from 'lucide-react'
import { useParams } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { contractorDetail } from '@/api/housing-queries'
import { userList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import { ChoiceField } from '@/components/choice-field'
import type { DataTableColumn } from '@/components/data-table'
import { DateField } from '@/components/date-field'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { FormDialog } from '@/components/form-dialog'
import { HistoryButton } from '@/components/history-button'
import { JobList } from '@/components/job-list'
import { ListView } from '@/components/list-view'
import { MemberList } from '@/components/member-list'
import { OwnSettings } from '@/components/own-settings'
import { PageHeader } from '@/components/page-header'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { QueryView } from '@/components/query-view'
import { RecentChanges } from '@/components/recent-changes'
import { RecordPicker, type Picked } from '@/components/record-picker'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { TextField } from '@/components/text-field'
import { ValidUntil } from '@/components/valid-until'
import { usePageTitle } from '@/hooks/use-page-title'
import { suspendItem } from '@/lib/contractor-items'
import { certificateKinds } from '@/lib/housing-labels'
import { useCan } from '@/lib/session-context'

type Contractor = QueryResult<'get_contractor'>
type Certificate = Contractor['certificates'][number]
type Kind = Certificate['kind']

const changesOf = { type: 'Contractor', idKey: 'certificateId' }

const searchIn = (certificate: Certificate) => [certificateKinds[certificate.kind], certificate.reference]

const kinds = Object.entries(certificateKinds).map(([value, label]) => ({ value: value as Kind, label }))

const addCertificate = (contractorId: string) => (
  <DialogButton
    size="sm"
    dialog={(control) => (
      <FormDialog
        control={control}
        action="add_certificate"
        title="Add certificate"
        done="Certificate added"
        description="A renewed certificate is a new one. The old one can stay."
        initial={{ kind: '' as Kind | '', reference: '', validUntil: '' }}
        toInput={({ kind, reference, validUntil }) => (kind && reference.trim() && validUntil ? { contractorId, kind, reference, validUntil } : null)}
      >
        {({ values, set, errors }) => (
          <>
            <ChoiceField label="Kind" options={kinds} value={values.kind} onChange={(kind) => set({ kind })} error={errors.kind} />
            <TextField
              label="Reference"
              hint="The number on the certificate."
              value={values.reference}
              onChange={(reference) => set({ reference })}
              error={errors.reference}
            />
            <DateField label="Last valid day" value={values.validUntil} onChange={(validUntil) => set({ validUntil })} error={errors.validUntil} />
          </>
        )}
      </FormDialog>
    )}
  >
    Add certificate
  </DialogButton>
)

function Jobs({ contractor: { id, openJobs } }: { contractor: Contractor }) {
  const heading = useId()
  if (!useCan()('work_orders.read')) return null
  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-3">
      <h2 id={heading} className="font-medium">
        Jobs
      </h2>
      <p className="text-sm text-muted-foreground">
        {openJobs} open in all buildings together. The list holds those you may see.
      </p>
      <JobList
        key={id}
        id="contractor-jobs"
        only={{ contractorId: id }}
        empty={<EmptyState icon={ClipboardListIcon} title="No jobs here" description="This contractor has none in the buildings you may see." />}
      />
    </section>
  )
}

const describeUser = ({ name }: { name: string }) => ({ label: name })

function Certificates({ contractor: { id, certificates } }: { contractor: Contractor }) {
  const heading = useId()
  const canManage = useCan()('contractors.manage')
  const columns = useMemo<DataTableColumn<Certificate>[]>(
    () => [
      { id: 'kind', header: 'Certificate', accessorFn: (certificate) => certificateKinds[certificate.kind] },
      { accessorKey: 'reference', header: 'Reference' },
      { accessorKey: 'validUntil', header: 'Valid until', cell: ({ row }) => <ValidUntil date={row.original.validUntil} /> },
      {
        id: 'actions',
        header: '',
        enableSorting: false,
        cell: ({ row: { original: certificate } }) => (
          <div className="flex items-center gap-1 md:justify-end">
            {canManage && (
              <DialogButton
                size="sm"
                variant="outline"
                aria-label={`Remove ${certificateKinds[certificate.kind]} ${certificate.reference}`}
                dialog={(control) => (
                  <PreviewConfirmDialog
                    control={control}
                    action="remove_certificate"
                    input={{ contractorId: id, certificateId: certificate.id }}
                    title="Remove certificate"
                    done="Certificate removed"
                    destructive
                  />
                )}
              >
                Remove
              </DialogButton>
            )}
            <HistoryButton
              aggregateType="Contractor"
              aggregateId={id}
              filter={{ key: 'certificateId', value: certificate.id }}
              label={`${certificateKinds[certificate.kind]} ${certificate.reference}`}
            />
          </div>
        ),
      },
    ],
    [id, canManage],
  )

  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-3">
      <div className="flex min-h-8 items-center justify-between gap-2">
        <h2 id={heading} className="font-medium">
          Certificates
        </h2>
        {canManage && addCertificate(id)}
      </div>
      <ListView
        // The certificates of another contractor are another list, not changes to this one.
        key={id}
        id="certificates"
        changesOf={changesOf}
        noun="certificates"
        searchLabel="Search certificates"
        columns={columns}
        rows={certificates}
        searchIn={searchIn}
        empty={<EmptyState icon={BadgeCheckIcon} title="No certificates yet" action={canManage && addCertificate(id)} />}
      />
    </section>
  )
}

function Users({ contractor: { id, users } }: { contractor: Contractor }) {
  const canManage = useCan()('contractors.manage')
  return (
    <MemberList
      title="People"
      members={users}
      empty="Nobody signs in for this contractor yet."
      add={
        canManage
          ? {
              label: 'Add person',
              dialog: (control) => (
                <FormDialog
                  control={control}
                  action="add_contractor_user"
                  title="Add person"
                  done="Person added"
                  description="They will see all jobs of this contractor."
                  initial={{ user: null as Picked | null }}
                  toInput={({ user }) => user && { contractorId: id, userId: user.id }}
                >
                  {({ values, set, errors }) => (
                    <RecordPicker
                      label="User"
                      hint="Someone with the contractor role."
                      list={userList}
                      noun="users"
                      only={{ role: ['contractor'] }}
                      describe={describeUser}
                      value={values.user}
                      onChange={(user) => set({ user }, 'userId')}
                      error={errors.userId}
                    />
                  )}
                </FormDialog>
              ),
            }
          : undefined
      }
      remove={
        canManage
          ? (user) => (control) => (
              <PreviewConfirmDialog
                control={control}
                action="remove_contractor_user"
                input={{ contractorId: id, userId: user.id }}
                title={`Remove ${user.name}`}
                done="Person removed"
                destructive
              />
            )
          : undefined
      }
    />
  )
}

export default function ContractorDetailPage() {
  const { id = '' } = useParams()
  const query = useQuery(contractorDetail.query(id))
  const can = useCan()
  usePageTitle(query.data?.name)

  return (
    <QueryView query={query} skeleton={<DetailSkeleton />} level={1}>
      {(contractor) => (
        <div className="flex flex-col gap-6">
          <PageHeader
            title={contractor.name}
            actions={
              <ActionMenu
                label={`Actions for ${contractor.name}`}
                subject={{ type: 'Contractor', id }}
                items={[can('contractors.manage') && suspendItem(contractor)]}
              />
            }
          >
            <StatusBadge tone={contractor.status === 'active' ? 'success' : 'warning'}>{contractor.status}</StatusBadge>
          </PageHeader>
          {contractor.status === 'suspended' && (
            <p className="text-sm text-muted-foreground">This contractor is suspended, so it gets no new jobs.</p>
          )}
          <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
            <div className="flex min-w-0 flex-col gap-6">
              <Certificates contractor={contractor} />
              <Jobs contractor={contractor} />
            </div>
            <div className="flex min-w-0 flex-col gap-6">
              <Users contractor={contractor} />
              <OwnSettings level="contractor" scopeId={id} name={contractor.name} />
              {can('history.read') && <RecentChanges aggregateType="Contractor" aggregateId={id} label={contractor.name} />}
            </div>
          </div>
        </div>
      )}
    </QueryView>
  )
}
