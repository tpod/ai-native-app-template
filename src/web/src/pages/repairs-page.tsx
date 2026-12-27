import { WrenchIcon } from 'lucide-react'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { RepairList } from '@/components/repair-list'
import { usePageTitle } from '@/hooks/use-page-title'

/** For officers: the repairs in their buildings. One is reported from the page of its home. */
export default function RepairsPage() {
  usePageTitle('Repairs')
  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Repairs" />
      <RepairList
        id="repairs"
        empty={<EmptyState icon={WrenchIcon} title="No repairs yet" description="Tenants report them, or you do on the page of a home." />}
      />
    </div>
  )
}
