import { useQuery } from '@tanstack/react-query'
import { ClipboardListIcon } from 'lucide-react'
import { Link, useParams } from 'react-router'
import { repairDetail } from '@/api/housing-queries'
import { ActionMenu, type MenuItem } from '@/components/action-menu'
import { Deadline } from '@/components/deadline'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { Facts, Section } from '@/components/facts'
import { JobList } from '@/components/job-list'
import { NewJob } from '@/components/new-job'
import { PageHeader } from '@/components/page-header'
import { PlannedRuns } from '@/components/planned-runs'
import { QueryView } from '@/components/query-view'
import { RecentChanges } from '@/components/recent-changes'
import { RepairSteps } from '@/components/repair-steps'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { formatDate, formatMoment } from '@/lib/app-time'
import { investigationOutcomes, repairCategories, repairDuties, repairStatuses, repairUrgencies } from '@/lib/housing-labels'
import {
  assessItem,
  cancelItem,
  closeItem,
  confirmItem,
  investigateItem,
  reopenItem,
  sendFindingsItem,
  workDoneItem,
  type Repair,
} from '@/lib/repair-items'
import { yesNo } from '@/lib/labels'
import { useCan } from '@/lib/session-context'

function Deadlines({ repair: { dueFor, dueAt, dueOn, investigation, canManage } }: { repair: Repair }) {
  const findingsDueAt = investigation?.dueAt
  if (!dueAt && !findingsDueAt) return null
  return (
    <ul className="flex flex-col gap-2 rounded-lg border p-4 font-medium">
      {dueFor && dueAt && (
        <li>
          <Deadline duty={repairDuties[dueFor]} at={dueAt} wholeDay={dueOn !== null} />
        </li>
      )}
      {canManage && findingsDueAt && (
        <li>
          <Deadline duty="Send the findings" at={findingsDueAt} wholeDay />
        </li>
      )}
    </ul>
  )
}

/** An officer reads it in the list of jobs, together with the contractor. */
function NextVisit({ repair: { canManage, nextVisitAt } }: { repair: Repair }) {
  if (canManage || !nextVisitAt) return null
  return (
    <p className="rounded-lg border p-4 font-medium">
      A contractor visits you on <time dateTime={nextVisitAt}>{formatMoment(nextVisitAt)}</time>
    </p>
  )
}

function Jobs({ repair }: { repair: Repair }) {
  const can = useCan()
  if (!repair.canManage || !can('work_orders.read')) return null
  // After the work, a job is for what is left, such as painting.
  const create = can('work_orders.manage') && (repair.status === 'assessed' || repair.status === 'work_done') && <NewJob repair={repair} />
  return (
    <Section title="Jobs" actions={create}>
      <JobList
        // The jobs of another repair are another list, not changes to this one.
        key={repair.id}
        id="repair-jobs"
        only={{ repairId: repair.id }}
        empty={
          <EmptyState
            icon={ClipboardListIcon}
            title="No jobs yet"
            description={repair.status === 'reported' ? 'Assess the repair first. Then you can give a contractor a job.' : undefined}
          />
        }
      />
    </Section>
  )
}

/** The question the tenant has to answer once the work is done. It is the one thing they do here, so it has buttons. */
function IsItSolved({ repair }: { repair: Repair }) {
  if (repair.canManage || repair.status !== 'work_done') return null
  return (
    <Section title="Is the problem solved?">
      {repair.confirmed && <p className="text-sm">You said that the problem is solved. We will close this repair.</p>}
      <div className="flex flex-wrap gap-2">
        {!repair.confirmed && <ItemButton item={confirmItem(repair)} />}
        <ItemButton item={reopenItem(repair)} outline />
      </div>
    </Section>
  )
}

const ItemButton = ({ item, outline }: { item: MenuItem; outline?: boolean }) =>
  'dialog' in item && (
    <DialogButton variant={outline ? 'outline' : undefined} dialog={item.dialog}>
      {item.label}
    </DialogButton>
  )

function Investigation({ repair: { investigation, status, canManage } }: { repair: Repair }) {
  if (!investigation) return null
  return (
    <Section title="Investigation">
      <p className="text-sm whitespace-pre-wrap wrap-anywhere">{investigation.findings}</p>
      <Facts
        facts={[
          ['Outcome', investigationOutcomes[investigation.outcome]],
          ['Home inspected', yesNo(investigation.physicalInspection)],
          ['Concluded on', formatDate(investigation.concludedOn)],
          ...(canManage ? [['Tenant informed', investigation.sentAt ? formatMoment(investigation.sentAt) : 'Not yet'] as [string, string]] : []),
        ]}
      />
      {canManage && !investigation.sentAt && status !== 'cancelled' && (
        <p className="text-sm text-muted-foreground">
          The app sends no email or letter. Give the tenant this summary in writing, then choose “Findings were sent” so that they can read it here too.
        </p>
      )}
    </Section>
  )
}

export default function RepairDetailPage() {
  const { id = '' } = useParams()
  const query = useQuery(repairDetail.query(id))
  const can = useCan()
  const title = query.data && repairCategories[query.data.category]
  usePageTitle(title)

  return (
    <QueryView query={query} skeleton={<DetailSkeleton />} level={1}>
      {(repair) => {
        // The server says whose repair it is to handle: an officer may also see one they reported as a tenant.
        const manage = repair.canManage && can('repairs.manage')
        const answer = repair.canManage && can('repairs.report')
        const place = `${repair.homeLabel}, ${repair.buildingName}`
        return (
          <div className="flex flex-col gap-6">
            <PageHeader
              title={repairCategories[repair.category]}
              actions={
                <ActionMenu
                  label={`Actions for ${repairCategories[repair.category]}`}
                  subject={{ type: 'Repair', id }}
                  items={[
                    manage && assessItem(repair),
                    manage && investigateItem(repair),
                    manage && sendFindingsItem(repair),
                    manage && workDoneItem(repair),
                    answer && confirmItem(repair),
                    answer && reopenItem(repair),
                    manage && closeItem(repair),
                    manage && cancelItem(repair),
                  ]}
                />
              }
            >
              <StatusBadge tone={repair.status === 'closed' ? 'success' : 'neutral'}>{repairStatuses[repair.status]}</StatusBadge>
              {repair.canManage && can('homes.read') ? (
                <Link className="text-sm underline underline-offset-4" to={`/homes/${repair.homeId}`}>
                  {place}
                </Link>
              ) : (
                <span className="text-sm text-muted-foreground">{place}</span>
              )}
            </PageHeader>
            {repair.status !== 'cancelled' && <RepairSteps repair={repair} />}
            <Deadlines repair={repair} />
            <NextVisit repair={repair} />
            <IsItSolved repair={repair} />
            <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
              <div className="flex min-w-0 flex-col gap-6">
                <Section title="Report">
                  <p className="text-sm whitespace-pre-wrap wrap-anywhere">{repair.description}</p>
                  <Facts
                    facts={[
                      ['Tenant', repair.tenantName],
                      ['Reported', formatMoment(repair.reportedAt)],
                      ...(repair.countsFrom !== repair.reportedAt ? [['Opened again', formatMoment(repair.countsFrom)] as [string, string]] : []),
                      ['Urgency', repair.urgency ? repairUrgencies[repair.urgency] : 'Not assessed yet'],
                      ['Immediate danger', yesNo(repair.immediateDanger)],
                      ['Risk to health', yesNo(repair.healthRisk)],
                      ['Inspection asked for', yesNo(repair.inspectionRequested)],
                      ...(repair.canManage && (repair.status === 'work_done' || repair.status === 'closed')
                        ? [['Tenant says it is solved', repair.confirmed ? 'Yes' : 'No answer yet'] as [string, string]]
                        : []),
                    ]}
                  />
                </Section>
                <Investigation repair={repair} />
                <Jobs repair={repair} />
              </div>
              <div className="flex min-w-0 flex-col gap-6">
                {/* Nothing more happens to a repair that is over. */}
                {repair.status !== 'closed' && repair.status !== 'cancelled' && (
                  <PlannedRuns subjectType="Repair" subjectId={id} name={repairCategories[repair.category]} />
                )}
                {can('history.read') && <RecentChanges aggregateType="Repair" aggregateId={id} label={repairCategories[repair.category]} />}
              </div>
            </div>
          </div>
        )
      }}
    </QueryView>
  )
}
