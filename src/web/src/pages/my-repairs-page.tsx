import { useQuery } from '@tanstack/react-query'
import { WrenchIcon } from 'lucide-react'
import { myHomes } from '@/api/housing-queries'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { RepairList } from '@/components/repair-list'
import { ReportRepair } from '@/components/report-repair'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'
import { useCan } from '@/lib/session-context'

const mine = { mine: true } as const

/** For tenants: what they reported, and the way to report more. */
export default function MyRepairsPage() {
  usePageTitle('My repairs')
  const canReport = useCan()('repairs.report')
  const { data: homes, error, refetch } = useQuery(myHomes({}))
  const report = canReport && homes && homes.length > 0 && (
    <ReportRepair homes={homes.map(({ id, label, buildingName }) => ({ id, label: `${label}, ${buildingName}` }))} />
  )

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="My repairs" actions={report} />
      {homes?.length === 0 && <p className="text-sm text-muted-foreground">You have no home here now, so you cannot report a repair. Ask your housing officer.</p>}
      {canReport && error && !homes && (
        <div role="alert" className="flex flex-wrap items-center gap-2 text-sm">
          <p>Your homes could not be loaded, so you cannot report a repair now.</p>
          <Button type="button" variant="outline" size="sm" onClick={() => void refetch()}>
            Try again
          </Button>
        </div>
      )}
      <RepairList id="my-repairs" only={mine} empty={<EmptyState icon={WrenchIcon} title="No repairs yet" action={report} />} />
    </div>
  )
}
