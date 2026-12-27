import { useQuery } from '@tanstack/react-query'
import { Link, useParams } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { workOrderDetail } from '@/api/housing-queries'
import { ActionMenu } from '@/components/action-menu'
import { Deadline } from '@/components/deadline'
import { Facts, Section, type Fact } from '@/components/facts'
import { PageHeader } from '@/components/page-header'
import { QueryView } from '@/components/query-view'
import { RecentChanges } from '@/components/recent-changes'
import { DetailSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { formatAmount } from '@/lib/amount'
import { formatMoment } from '@/lib/app-time'
import { jobStatuses } from '@/lib/housing-labels'
import { cancelJobItem, completeJobItem, isOpenJob, planVisitItem } from '@/lib/job-items'
import { yesNo } from '@/lib/labels'
import { useCan } from '@/lib/session-context'

const nameOf = (job: QueryResult<'get_work_order'>) => `Job in ${job.homeLabel}, ${job.buildingName}`

export default function JobDetailPage() {
  const { id = '' } = useParams()
  const query = useQuery(workOrderDetail.query(id))
  const can = useCan()
  usePageTitle(query.data && nameOf(query.data))

  return (
    <QueryView query={query} skeleton={<DetailSkeleton />} level={1}>
      {(job) => {
        // The server says who is responsible for the building: a user of the contractor sees the job as well.
        const manage = job.canManage && can('work_orders.manage')
        const work = can('work_orders.work')
        const facts: Fact[] = [
          ['Address', `${job.homeLabel}, ${job.address}`],
          [
            'Contractor',
            can('contractors.read') ? (
              <Link className="underline underline-offset-4" to={`/contractors/${job.contractorId}`}>
                {job.contractorName}
              </Link>
            ) : (
              job.contractorName
            ),
          ],
          ['Visit', job.visitAt ? formatMoment(job.visitAt) : 'Not planned yet'],
          ['Gas work', yesNo(job.gasWork)],
          ['Estimate', formatAmount(job.estimate)],
        ]
        return (
          <div className="flex flex-col gap-6">
            <PageHeader
              title={nameOf(job)}
              actions={
                <ActionMenu
                  label={`Actions for ${nameOf(job)}`}
                  subject={{ type: 'WorkOrder', id }}
                  items={[work && planVisitItem(job), work && completeJobItem(job), manage && cancelJobItem(job)]}
                />
              }
            >
              <StatusBadge tone={job.status === 'done' ? 'success' : 'neutral'}>{jobStatuses[job.status]}</StatusBadge>
              {job.canManage && can('repairs.read') && (
                <Link className="text-sm underline underline-offset-4" to={`/repairs/${job.repairId}`}>
                  Repair
                </Link>
              )}
            </PageHeader>
            {job.dueAt && isOpenJob(job) && (
              <p className="rounded-lg border p-4 font-medium">
                <Deadline duty="Finish" at={job.dueAt} wholeDay={job.dueOn !== null} />
              </p>
            )}
            <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
              <Section title="Job">
                <p className="text-sm whitespace-pre-wrap wrap-anywhere">{job.instructions}</p>
                <Facts facts={facts} />
              </Section>
              {can('history.read') && <RecentChanges aggregateType="WorkOrder" aggregateId={id} label={nameOf(job)} />}
            </div>
          </div>
        )
      }}
    </QueryView>
  )
}
