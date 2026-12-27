import { ClipboardListIcon } from 'lucide-react'
import { EmptyState } from '@/components/empty-state'
import { JobList } from '@/components/job-list'
import { PageHeader } from '@/components/page-header'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

/** For a contractor: the jobs of their firm. For an officer: those in their buildings. */
export default function JobsPage() {
  usePageTitle('Jobs')
  const creates = useCan()('work_orders.manage')
  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Jobs" />
      <JobList
        id="jobs"
        empty={
          <EmptyState
            icon={ClipboardListIcon}
            title="No jobs yet"
            description={creates ? 'You create one on the page of a repair.' : 'New ones appear here as soon as your firm gets them.'}
          />
        }
      />
    </div>
  )
}
