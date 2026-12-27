import { useQuery } from '@tanstack/react-query'
import { WrenchIcon } from 'lucide-react'
import { myHomes } from '@/api/housing-queries'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { RepairList } from '@/components/repair-list'
import { ReportRepair } from '@/components/report-repair'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

const mine = { mine: true } as const

/** For tenants: what they reported, and the way to report more. */
export default function MyRepairsPage() {
  usePageTitle('My repairs')
  const canReport = useCan()('repairs.report')
  const homes = useQuery(myHomes({})).data
  const report = canReport && homes && homes.length > 0 && (
    <ReportRepair homes={homes.map(({ id, label, buildingName }) => ({ id, label: `${label}, ${buildingName}` }))} />
  )

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="My repairs" actions={report} />
      {homes?.length === 0 && <p className="text-sm text-muted-foreground">You have no home here now, so you cannot report a repair. Ask your housing officer.</p>}
      <RepairList id="my-repairs" only={mine} empty={<EmptyState icon={WrenchIcon} title="No repairs yet" action={report} />} />
    </div>
  )
}
